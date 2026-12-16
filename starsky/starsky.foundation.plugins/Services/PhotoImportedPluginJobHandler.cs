using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.injection;
using starsky.foundation.metaupdate.Interfaces;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Helpers;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.plugins.Models;
using starsky.foundation.worker.Interfaces;

namespace starsky.foundation.plugins.Services;

/// <summary>
///     Runs every plugin that is bound to photo.imported.v1 for one queued event.
///     This handler never throws for a plugin problem: the failure is recorded and logged.
///     Loop protection: a result is only ever written to the suggestion store. Nothing here
///     modifies the photo, writes metadata or queues another event, so a plugin can not
///     trigger itself. In addition each (plugin, photo) pair runs at most once per result
///     lifetime, see <see cref="IPluginSuggestionStore.TryBegin" />.
/// </summary>
[Service(typeof(IBackgroundJobHandler), InjectionLifetime = InjectionLifetime.Scoped)]
public sealed class PhotoImportedPluginJobHandler(
	IPluginRegistry registry,
	IQuery query,
	IMetaUpdateRunner metaUpdateRunner,
	AppSettings appSettings,
	IPluginSuggestionStore store,
	IWebLogger logger) : IBackgroundJobHandler
{
	public string JobType => PluginConstants.PhotoImportedJobType;

	public Task ExecuteAsync(string? payloadJson, CancellationToken cancellationToken)
	{
		if ( string.IsNullOrWhiteSpace(payloadJson) )
		{
			logger.LogError("[Plugins] event without payload ignored");
			return Task.CompletedTask;
		}

		PhotoImportedEventV1? photoEvent;
		try
		{
			photoEvent = JsonSerializer.Deserialize<PhotoImportedEventV1>(payloadJson,
				PluginEventPublisher.JsonOptions);
		}
		catch ( JsonException exception )
		{
			logger.LogError(exception, "[Plugins] invalid event payload ignored");
			return Task.CompletedTask;
		}

		if ( photoEvent is not
			 { SchemaVersion: PluginConstants.EventSchemaVersion, Event: PluginConstants
				 .EventPhotoImportedV1 } || string.IsNullOrEmpty(photoEvent.Photo.FileHash) )
		{
			logger.LogError("[Plugins] unsupported event ignored");
			return Task.CompletedTask;
		}

		return RunPluginsAsync(photoEvent, payloadJson, cancellationToken);
	}

	private async Task RunPluginsAsync(PhotoImportedEventV1 photoEvent, string payloadJson,
		CancellationToken cancellationToken)
	{
		var input = System.Text.Encoding.UTF8.GetBytes(payloadJson);
		var limits = registry.Limits;
		foreach ( var plugin in registry.GetPlugins() )
		{
			if ( plugin.Manifest.Event != photoEvent.Event )
			{
				continue;
			}

			cancellationToken.ThrowIfCancellationRequested();
			await RunPluginAsync(plugin, photoEvent, input, limits, cancellationToken);
		}
	}

	private async Task RunPluginAsync(LoadedPlugin plugin, PhotoImportedEventV1 photoEvent,
		byte[] input, PluginLimits limits, CancellationToken cancellationToken)
	{
		var id = plugin.Manifest.Id;
		var photo = photoEvent.Photo;
		if ( !store.TryBegin(id, plugin.Manifest.Version, photo.FileHash, photo.FilePath) )
		{
			logger.LogDebug($"[Plugins] {LogText.Escape(id)} already handled " +
							$"{LogText.Escape(photo.FileHash)}, skipped");
			return;
		}

		try
		{
			// the sandbox is synchronous (native code): keep it off the async caller
			var output = await Task.Run(() => plugin.Sandbox.Execute(input, cancellationToken),
				cancellationToken);
			var tags = PluginOutputParser.ParseTags(output, limits);
			await WriteSuggestedTagsAsync(photo, tags);
			store.Complete(id, photo.FileHash, tags);
		}
		catch ( PluginException exception )
		{
			store.Fail(id, photo.FileHash, exception.ErrorCode);
			logger.LogError($"[Plugins] {LogText.Escape(id)} failed for " +
							$"{LogText.Escape(photo.FilePath)}: {exception.ErrorCode} - " +
							$"{LogText.Escape(exception.Message)}");
		}
		catch ( OperationCanceledException )
		{
			store.Fail(id, photo.FileHash, "cancelled");
			throw;
		}
		catch ( Exception exception )
		{
			store.Fail(id, photo.FileHash, "error");
			logger.LogError(exception, $"[Plugins] {LogText.Escape(id)} crashed for " +
									   $"{LogText.Escape(photo.FilePath)}");
		}
	}

	/// <summary>
	///     Saves the result, only when WriteTagsToPhoto is on: in SuggestedTags and as real tags
	///     through the normal metadata update. Tags the photo already has or that the user
	///     rejected are never added.
	/// </summary>
	private async Task WriteSuggestedTagsAsync(PhotoImportedPhoto photo, string[] tags)
	{
		// switched off: nothing is written to the database, the tags are only kept in memory
		// (IPluginSuggestionStore) and available through /api/plugins/suggestions
		if ( tags.Length == 0 || !appSettings.Plugins.WriteTagsToPhoto )
		{
			return;
		}

		var item = await query.GetObjectByFilePathAsync(photo.FilePath);
		if ( item == null )
		{
			throw new PluginException(PluginErrorKind.PhotoNotFound,
				"photo is no longer in the index");
		}

		// moved onto, or replaced by, another file since the import
		if ( item.FileHash != photo.FileHash )
		{
			throw new PluginException(PluginErrorKind.PhotoNotFound,
				"photo changed since the import");
		}

		var merged = SuggestedTagsMerger.Merge(item.SuggestedTags, tags, item.Tags,
			item.RejectedTags);
		if ( merged != ( item.SuggestedTags ?? string.Empty ) )
		{
			item.SuggestedTags = merged;
			await query.UpdateItemAsync(item);
		}

		await WriteTagsAsync(item, tags);
	}

	private async Task WriteTagsAsync(FileIndexItem item, string[] tags)
	{
		// reuse the merge: what it adds to an empty list is exactly what is allowed to be a tag
		var newTags = SuggestedTagsMerger.Merge(null, tags, item.Tags, item.RejectedTags);
		if ( newTags.Length == 0 )
		{
			return;
		}

		// the same flow as /api/update: database, ExifTool (file + xmp) and the clients are updated.
		// It does not raise a plugin event, so this can not start another plugin run
		var result = await metaUpdateRunner.UpdateAsync(
			new FileIndexItem(item.FilePath!) { Tags = newTags }, [item.FilePath!],
			true, false, 0);
		if ( result.AllNotFound || result.Results.Exists(p =>
				p.Status != FileIndexItem.ExifStatus.Ok) )
		{
			logger.LogError($"[Plugins] tags could not be written to " +
							$"{LogText.Escape(item.FilePath)}, only SuggestedTags is set");
		}
	}
}
