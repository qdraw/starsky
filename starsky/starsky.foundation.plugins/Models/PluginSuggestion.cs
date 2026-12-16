using System;
using System.Text.Json.Serialization;

namespace starsky.foundation.plugins.Models;

public enum PluginRunStatus
{
	Pending = 0,
	Succeeded = 1,
	Failed = 2
}

/// <summary>
///     Result of one plugin for one photo. Held in memory only
/// </summary>
public sealed class PluginSuggestion
{
	public string PluginId { get; init; } = string.Empty;
	public string PluginVersion { get; init; } = string.Empty;
	public string FileHash { get; init; } = string.Empty;
	public string FilePath { get; init; } = string.Empty;
	[JsonConverter(typeof(JsonStringEnumConverter))]
	public PluginRunStatus Status { get; init; }

	/// <summary>
	///     Short machine readable reason when failed, never contains plugin output
	/// </summary>
	public string? ErrorCode { get; init; }

	public string[] Tags { get; init; } = [];
	public DateTime CreatedUtc { get; init; }
	public DateTime ExpiresUtc { get; init; }
}
