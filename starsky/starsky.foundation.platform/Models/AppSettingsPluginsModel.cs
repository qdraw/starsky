using System.Collections.Generic;

namespace starsky.foundation.platform.Models;

/// <summary>
///     Settings for sandboxed WebAssembly plugins.
///     Everything is off by default: a plugin only runs when an administrator enables the
///     feature AND lists the plugin manifest explicitly (no directory scanning, no upload).
///     Env: app__Plugins__Enabled=true
/// </summary>
public sealed class AppSettingsPluginsModel
{
	/// <summary>
	///     Hard upper bounds. Values above this are clamped, so a typo in the configuration
	///     can not turn the sandbox limits into 'unlimited'.
	/// </summary>
	public const int MaxAllowedExecutionMilliseconds = 30_000;

	public const long MaxAllowedMemoryBytes = 256L * 1024 * 1024;
	public const int MaxAllowedInputOutputBytes = 1024 * 1024;
	public const int MaxAllowedStoredResults = 100_000;

	/// <summary>
	///     Master switch, disabled by default
	/// </summary>
	public bool Enabled { get; set; }

	/// <summary>
	///     true (default): the suggested tags are saved in SuggestedTags and added to the photo
	///     (Tags in the database, file/sidecar through the normal metadata update). Tags the photo
	///     already has or that the user rejected are skipped.
	///     false: nothing is written to the database or the file. The tags are only kept in memory
	///     for a limited time and read with GET /api/plugins/suggestions.
	/// </summary>
	public bool WriteTagsToPhoto { get; set; } = true;

	/// <summary>
	///     Administrator-configured plugins, each entry points to a plugin.json on the local disk
	/// </summary>
	public List<AppSettingsPluginEntry> Items { get; set; } = [];

	/// <summary>
	///     Wall-clock limit per execution (epoch interruption)
	/// </summary>
	public int MaxExecutionMilliseconds { get; set; } = 2_000;

	/// <summary>
	///     Deterministic CPU limit per execution (Wasmtime 'fuel', roughly one unit per instruction)
	/// </summary>
	public ulong MaxFuel { get; set; } = 200_000_000;

	/// <summary>
	///     Maximum linear memory a plugin may use (bytes)
	/// </summary>
	public long MaxMemoryBytes { get; set; } = 16L * 1024 * 1024;

	/// <summary>
	///     Maximum size of the JSON event that is passed in
	/// </summary>
	public int MaxInputBytes { get; set; } = 16 * 1024;

	/// <summary>
	///     Maximum size of the JSON result that is accepted from the plugin
	/// </summary>
	public int MaxOutputBytes { get; set; } = 16 * 1024;

	/// <summary>
	///     Maximum size of the .wasm file that is loaded
	/// </summary>
	public int MaxWasmFileBytes { get; set; } = 5 * 1024 * 1024;

	public int MaxTagsPerResult { get; set; } = 20;

	public int MaxTagLength { get; set; } = 64;

	/// <summary>
	///     Maximum number of results kept in memory (oldest are evicted first)
	/// </summary>
	public int MaxStoredResults { get; set; } = 1_000;

	/// <summary>
	///     How long a result (or a failure marker) is kept in memory
	/// </summary>
	public int ResultTimeToLiveMinutes { get; set; } = 24 * 60;
}

/// <summary>
///     One configured plugin
/// </summary>
public sealed class AppSettingsPluginEntry
{
	/// <summary>
	///     Full path to the plugin.json manifest
	/// </summary>
	public string ManifestPath { get; set; } = string.Empty;

	/// <summary>
	///     Per plugin switch, only used when the master switch is on
	/// </summary>
	public bool Enabled { get; set; } = true;

	/// <summary>
	///     Capabilities the administrator allows this plugin to use. A plugin that asks for a
	///     capability that is not listed here is not loaded. Empty by default (nothing granted)
	/// </summary>
	public List<string> GrantedCapabilities { get; set; } = [];
}
