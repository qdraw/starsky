using System;

namespace starsky.foundation.plugins.Models;

/// <summary>
///     Versioned event that is serialized to JSON and passed into the sandbox.
///     Additive changes keep the version, anything else gets a new event name.
///     Contains no GPS data and no absolute host paths.
/// </summary>
public sealed class PhotoImportedEventV1
{
	public int SchemaVersion { get; init; } = PluginConstants.EventSchemaVersion;
	public string Event { get; init; } = PluginConstants.EventPhotoImportedV1;
	public Guid EventId { get; init; } = Guid.NewGuid();
	public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
	public PhotoImportedPhoto Photo { get; init; } = new();
}

public sealed class PhotoImportedPhoto
{
	/// <summary>
	///     Content hash, the stable photo identifier
	/// </summary>
	public string FileHash { get; init; } = string.Empty;

	/// <summary>
	///     Starsky sub path (not a host path)
	/// </summary>
	public string FilePath { get; init; } = string.Empty;

	public string FileName { get; init; } = string.Empty;
	public string ImageFormat { get; init; } = string.Empty;
	public int ImageWidth { get; init; }
	public int ImageHeight { get; init; }
	public DateTime DateTime { get; init; }
	public string Make { get; init; } = string.Empty;
	public string Model { get; init; } = string.Empty;
	public string Title { get; init; } = string.Empty;
	public string Description { get; init; } = string.Empty;

	/// <summary>
	///     Tags that are already on the photo
	/// </summary>
	public string[] Tags { get; init; } = [];
}

/// <summary>
///     What a plugin must return: {"schemaVersion":1,"tags":["a","b"]}
/// </summary>
public sealed class PluginTagsOutputV1
{
	public int SchemaVersion { get; init; }
	public string[]? Tags { get; init; }
}
