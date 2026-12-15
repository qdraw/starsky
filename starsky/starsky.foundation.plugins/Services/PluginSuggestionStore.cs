using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using starsky.foundation.injection;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.plugins.Models;

[assembly: InternalsVisibleTo("starskytest")]

namespace starsky.foundation.plugins.Services;

/// <summary>
///     In-memory, bounded. Lifetime: ResultTimeToLiveMinutes (default 24 hours) per entry, at most
///     MaxStoredResults entries (the oldest are evicted first). Nothing is persisted: after a restart
///     the store is empty and suggestions have to be created again (re-import). That is intentional,
///     suggestions are hints, not data that Starsky has to keep.
/// </summary>
[Service(typeof(IPluginSuggestionStore), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class PluginSuggestionStore(AppSettings appSettings) : IPluginSuggestionStore
{
	private readonly Lock _lock = new();
	private readonly Dictionary<string, PluginSuggestion> _items = new();

	/// <summary>
	///     Test hook
	/// </summary>
	internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

	public int Count
	{
		get
		{
			lock ( _lock )
			{
				PurgeExpired();
				return _items.Count;
			}
		}
	}

	public bool TryBegin(string pluginId, string pluginVersion, string fileHash, string filePath)
	{
		var limits = PluginLimits.From(appSettings.Plugins);
		lock ( _lock )
		{
			PurgeExpired();
			var key = Key(pluginId, fileHash);
			if ( _items.ContainsKey(key) )
			{
				return false;
			}

			EvictOldest(limits.MaxStoredResults - 1);
			var now = UtcNow();
			_items[key] = new PluginSuggestion
			{
				PluginId = pluginId,
				PluginVersion = pluginVersion,
				FileHash = fileHash,
				FilePath = filePath,
				Status = PluginRunStatus.Pending,
				CreatedUtc = now,
				ExpiresUtc = now.Add(limits.ResultTimeToLive)
			};
			return true;
		}
	}

	public void Complete(string pluginId, string fileHash, IReadOnlyList<string> tags)
	{
		Replace(pluginId, fileHash, current => new PluginSuggestion
		{
			PluginId = current.PluginId,
			PluginVersion = current.PluginVersion,
			FileHash = current.FileHash,
			FilePath = current.FilePath,
			Status = PluginRunStatus.Succeeded,
			Tags = [.. tags],
			CreatedUtc = current.CreatedUtc,
			ExpiresUtc = current.ExpiresUtc
		});
	}

	public void Fail(string pluginId, string fileHash, string errorCode)
	{
		// the marker stays until it expires: a failing plugin is not retried for the same photo
		Replace(pluginId, fileHash, current => new PluginSuggestion
		{
			PluginId = current.PluginId,
			PluginVersion = current.PluginVersion,
			FileHash = current.FileHash,
			FilePath = current.FilePath,
			Status = PluginRunStatus.Failed,
			ErrorCode = errorCode,
			CreatedUtc = current.CreatedUtc,
			ExpiresUtc = current.ExpiresUtc
		});
	}

	public IReadOnlyList<PluginSuggestion> GetByFilePath(string filePath)
	{
		lock ( _lock )
		{
			PurgeExpired();
			return _items.Values
				.Where(p => p.FilePath == filePath)
				.OrderBy(p => p.PluginId, StringComparer.Ordinal)
				.ToList();
		}
	}

	private void Replace(string pluginId, string fileHash,
		Func<PluginSuggestion, PluginSuggestion> update)
	{
		lock ( _lock )
		{
			var key = Key(pluginId, fileHash);
			// evicted or expired in the meantime: drop the result instead of resurrecting it
			if ( _items.TryGetValue(key, out var current) )
			{
				_items[key] = update(current);
			}
		}
	}

	private static string Key(string pluginId, string fileHash)
	{
		return $"{pluginId}|{fileHash}";
	}

	private void PurgeExpired()
	{
		var now = UtcNow();
		foreach ( var key in _items.Where(p => p.Value.ExpiresUtc <= now).Select(p => p.Key)
					 .ToList() )
		{
			_items.Remove(key);
		}
	}

	private void EvictOldest(int keep)
	{
		if ( _items.Count <= keep )
		{
			return;
		}

		var remove = _items.OrderBy(p => p.Value.CreatedUtc).Take(_items.Count - Math.Max(keep, 0))
			.Select(p => p.Key).ToList();
		foreach ( var key in remove )
		{
			_items.Remove(key);
		}
	}
}
