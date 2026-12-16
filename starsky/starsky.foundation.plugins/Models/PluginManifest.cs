using System.Collections.Generic;

namespace starsky.foundation.plugins.Models;

/// <summary>
///     plugin.json: exactly one event bound to exactly one exported method
/// </summary>
public sealed class PluginManifest
{
	public int SchemaVersion { get; init; }

	/// <summary>
	///     Stable identifier, lowercase letters, digits, '.', '_' and '-'
	/// </summary>
	public string Id { get; init; } = string.Empty;

	/// <summary>
	///     Semantic version of the plugin itself
	/// </summary>
	public string Version { get; init; } = string.Empty;

	/// <summary>
	///     File name of the module, must sit next to the manifest
	/// </summary>
	public string Wasm { get; init; } = string.Empty;

	/// <summary>
	///     Event name, see <see cref="PluginConstants" />
	/// </summary>
	public string Event { get; init; } = string.Empty;

	/// <summary>
	///     Exported Wasm function that handles the event
	/// </summary>
	public string Method { get; init; } = string.Empty;

	/// <summary>
	///     Capabilities the plugin asks for. Asking is not getting: the administrator has to grant
	///     each one per plugin (AppSettingsPluginEntry.GrantedCapabilities). Empty by default
	/// </summary>
	public IReadOnlyList<string>? Capabilities { get; init; } = [];
}
