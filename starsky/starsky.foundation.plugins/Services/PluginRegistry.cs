using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Helpers;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.plugins.Models;

namespace starsky.foundation.plugins.Services;

[Service(typeof(IPluginRegistry), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class PluginRegistry(AppSettings appSettings, IWebLogger logger)
	: IPluginRegistry, IDisposable
{
	private readonly Lock _lock = new();
	private readonly List<PluginLoadFailure> _failures = [];
	private readonly List<LoadedPlugin> _plugins = [];
	private bool _disposed;

	public bool IsLoaded { get; private set; }

	public IReadOnlyList<LoadedPlugin> GetPlugins()
	{
		lock ( _lock )
		{
			return _plugins.ToList();
		}
	}

	public IReadOnlyList<PluginLoadFailure> GetFailures()
	{
		lock ( _lock )
		{
			return _failures.ToList();
		}
	}

	public PluginLimits Limits => PluginLimits.From(appSettings.Plugins);

	public void Load()
	{
		lock ( _lock )
		{
			if ( IsLoaded || _disposed )
			{
				return;
			}

			IsLoaded = true;
			var settings = appSettings.Plugins;
			if ( settings is not { Enabled: true } )
			{
				return;
			}

			var limits = PluginLimits.From(settings);
			foreach ( var entry in settings.Items )
			{
				if ( !entry.Enabled )
				{
					logger.LogInformation($"[Plugins] skipped, disabled: {LogText.Escape(entry.ManifestPath)}");
					continue;
				}

				LoadEntry(entry, limits);
			}

			logger.LogInformation($"[Plugins] loaded {_plugins.Count} plugin(s), " +
								  $"{_failures.Count} rejected");
		}
	}

	private void LoadEntry(AppSettingsPluginEntry entry, PluginLimits limits)
	{
		var (manifest, wasm, errors) =
			PluginManifestParser.Load(entry.ManifestPath, limits.MaxWasmFileBytes);
		if ( manifest == null || wasm == null )
		{
			Reject(entry.ManifestPath, PluginManifestParser.Describe(errors));
			return;
		}

		var capabilityErrors = PluginCapabilityPolicy.Check(manifest.Capabilities,
			entry.GrantedCapabilities, PluginCapabilityPolicy.Known);
		if ( capabilityErrors.Count > 0 )
		{
			Reject(entry.ManifestPath, PluginManifestParser.Describe(capabilityErrors));
			return;
		}

		if ( _plugins.Exists(p => p.Manifest.Id == manifest.Id) )
		{
			Reject(entry.ManifestPath, $"duplicate plugin id '{manifest.Id}'");
			return;
		}

		try
		{
			var sandbox = new WasmPluginSandbox(wasm, manifest.Method, limits);
			_plugins.Add(new LoadedPlugin(manifest, sandbox));
			logger.LogInformation($"[Plugins] loaded {LogText.Escape(manifest.Id)} {LogText.Escape(manifest.Version)}");
		}
		catch ( PluginException exception )
		{
			Reject(entry.ManifestPath, $"{exception.ErrorCode}: {exception.Message}");
		}
	}

	private void Reject(string manifestPath, string reason)
	{
		_failures.Add(new PluginLoadFailure(manifestPath, reason));
		logger.LogError($"[Plugins] rejected {LogText.Escape(manifestPath)}: {LogText.Escape(reason)}");
	}

	public void Dispose()
	{
		lock ( _lock )
		{
			_disposed = true;
			foreach ( var plugin in _plugins )
			{
				plugin.Sandbox.Dispose();
			}

			_plugins.Clear();
		}
	}
}
