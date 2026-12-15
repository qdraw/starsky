using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using starsky.foundation.database.Models;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.plugins.Models;
using starsky.foundation.worker.Helpers;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;

namespace starsky.foundation.plugins.Services;

/// <summary>
///     Turns an imported photo into a versioned event and puts it on the existing update queue.
///     Plugins never run on the import path itself.
/// </summary>
[Service(typeof(IPluginEventPublisher), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class PluginEventPublisher(
	IPluginRegistry registry,
	IUpdateBackgroundTaskQueue queue,
	IWebLogger logger) : IPluginEventPublisher
{
	internal static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private const int MaxDescriptionLength = 1000;
	private const int MaxExistingTags = 100;

	public async Task PublishPhotoImportedAsync(FileIndexItem? item)
	{
		try
		{
			// no work at all for the default configuration (disabled)
			if ( item == null || !registry.IsLoaded || registry.Plugins.Count == 0 ||
				 string.IsNullOrEmpty(item.FileHash) || string.IsNullOrEmpty(item.FilePath) )
			{
				return;
			}

			var payload = JsonSerializer.Serialize(CreateEvent(item), JsonOptions);
			await queue.QueueJobAsync(new BackgroundTaskQueueJob
			{
				// the queue merges identical (type, metadata) jobs in one batch
				MetaData = $"plugin {PluginConstants.EventPhotoImportedV1} {item.FileHash}",
				TraceParentId = Activity.Current?.Id,
				PriorityLane = ProcessTaskQueue.PriorityLaneUpdate,
				JobType = PluginConstants.PhotoImportedJobType,
				PayloadJson = payload
			});
		}
		catch ( Exception exception )
		{
			// a plugin problem must never influence the import
			logger.LogError(exception, "[Plugins] could not queue photo.imported event");
		}
	}

	internal static PhotoImportedEventV1 CreateEvent(FileIndexItem item)
	{
		return new PhotoImportedEventV1
		{
			Photo = new PhotoImportedPhoto
			{
				FileHash = item.FileHash ?? string.Empty,
				FilePath = item.FilePath ?? string.Empty,
				FileName = item.FileName ?? string.Empty,
				ImageFormat = item.ImageFormat.ToString(),
				ImageWidth = item.ImageWidth,
				ImageHeight = item.ImageHeight,
				DateTime = item.DateTime,
				Make = item.Make,
				Model = item.Model,
				Title = Truncate(item.Title),
				Description = Truncate(item.Description),
				Tags = ( item.Tags ?? string.Empty )
					.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
					.Take(MaxExistingTags).ToArray()
			}
		};
	}

	private static string Truncate(string? value)
	{
		if ( string.IsNullOrEmpty(value) )
		{
			return string.Empty;
		}

		return value.Length <= MaxDescriptionLength ? value : value[..MaxDescriptionLength];
	}
}
