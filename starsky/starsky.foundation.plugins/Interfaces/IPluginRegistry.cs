using System.Collections.Generic;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;

namespace starsky.foundation.plugins.Interfaces;

public interface IPluginRegistry
{
	/// <summary>
	///     True after <see cref="Load" /> ran. Hosts without the background worker (the CLI tools)
	///     never call Load, so plugins never fire there
	/// </summary>
	bool IsLoaded { get; }

	/// <summary>
	///     Enabled and valid plugins
	/// </summary>
	IReadOnlyList<LoadedPlugin> Plugins { get; }

	/// <summary>
	///     Problems found while loading (path + reasons), kept for diagnostics and tests
	/// </summary>
	IReadOnlyList<PluginLoadFailure> Failures { get; }

	PluginLimits Limits { get; }

	/// <summary>
	///     Load the configured plugins; safe to call more than once
	/// </summary>
	void Load();
}

public sealed record PluginLoadFailure(string ManifestPath, string Reason);

public sealed record LoadedPlugin(PluginManifest Manifest, WasmPluginSandbox Sandbox);
