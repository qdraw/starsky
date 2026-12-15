using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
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

		// the sandbox is synchronous (native code): keep it off the async caller
		return Task.Run(() => RunPlugins(photoEvent, payloadJson, cancellationToken),
			cancellationToken);
	}

	private void RunPlugins(PhotoImportedEventV1 photoEvent, string payloadJson,
		CancellationToken cancellationToken)
	{
		var input = System.Text.Encoding.UTF8.GetBytes(payloadJson);
		var limits = registry.Limits;
		foreach ( var plugin in registry.Plugins )
		{
			if ( plugin.Manifest.Event != photoEvent.Event )
			{
				continue;
			}

			cancellationToken.ThrowIfCancellationRequested();
			RunPlugin(plugin, photoEvent, input, limits, cancellationToken);
		}
	}

	private void RunPlugin(LoadedPlugin plugin, PhotoImportedEventV1 photoEvent, byte[] input,
		PluginLimits limits, CancellationToken cancellationToken)
	{
		var id = plugin.Manifest.Id;
		var photo = photoEvent.Photo;
		if ( !store.TryBegin(id, plugin.Manifest.Version, photo.FileHash, photo.FilePath) )
		{
			logger.LogDebug($"[Plugins] {LogText.Escape(id)} already handled {LogText.Escape(photo.FileHash)}, skipped");
			return;
		}

		try
		{
			var output = plugin.Sandbox.Execute(input, cancellationToken);
			IReadOnlyList<string> tags = PluginOutputParser.ParseTags(output, limits);
			store.Complete(id, photo.FileHash, tags);
		}
		catch ( PluginException exception )
		{
			store.Fail(id, photo.FileHash, exception.ErrorCode);
			logger.LogError($"[Plugins] {LogText.Escape(id)} failed for {LogText.Escape(photo.FilePath)}: " +
							$"{exception.ErrorCode} - {LogText.Escape(exception.Message)}");
		}
		catch ( OperationCanceledException )
		{
			store.Fail(id, photo.FileHash, "cancelled");
			throw;
		}
		catch ( Exception exception )
		{
			store.Fail(id, photo.FileHash, "error");
			logger.LogError(exception, $"[Plugins] {LogText.Escape(id)} crashed for {LogText.Escape(photo.FilePath)}");
		}
	}
}
