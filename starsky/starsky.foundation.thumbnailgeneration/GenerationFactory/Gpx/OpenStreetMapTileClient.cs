using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.http.Interfaces;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

/// <summary>
///     Gets tiles from the public OpenStreetMap tile server, see
///     https://operations.osmfoundation.org/policies/tiles/ : identify the app with a
///     User-Agent and do not hammer the server. So: few tiles per image, two requests at a time
///     and after a failure (offline, blocked, rate limited) it stays quiet for a while.
///     The user-agent is generic on purpose, it contains no user details.
/// </summary>
[Service(typeof(IOpenStreetMapTileClient), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class OpenStreetMapTileClient(IHttpProvider httpProvider, IWebLogger logger)
	: IOpenStreetMapTileClient
{
	internal const string UserAgent = "Starsky-GpxThumbnail/1.0 (+https://github.com/qdraw/starsky)";
	[SuppressMessage("Sonar",
		"S1075: Refactor your code not to use hardcoded absolute paths or URIs",
		Justification = "The public OpenStreetMap tile server is the fixed source of the map")]
	internal const string TileUrlFormat = "https://tile.openstreetmap.org/{0}/{1}/{2}.png";
	internal const int MaxTileBytes = 1024 * 1024;

	internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
	internal static readonly TimeSpan BackoffAfterFailure = TimeSpan.FromMinutes(2);

	private readonly SemaphoreSlim _concurrency = new(2);
	private long _skipUntilTicks;

	public async Task<Dictionary<MapTileKey, byte[]>?> GetTilesAsync(
		IReadOnlyCollection<MapTileKey> tiles)
	{
		if ( tiles.Count == 0 || DateTime.UtcNow.Ticks < Interlocked.Read(ref _skipUntilTicks) )
		{
			return null;
		}

		var downloads = new List<Task<(MapTileKey, byte[]?)>>();
		foreach ( var tile in tiles )
		{
			downloads.Add(GetTileAsync(tile));
		}

		var results = await Task.WhenAll(downloads);
		var output = new Dictionary<MapTileKey, byte[]>();
		foreach ( var (key, bytes) in results )
		{
			if ( bytes == null )
			{
				return null;
			}

			output[key] = bytes;
		}

		return output;
	}

	/// <summary>
	///     Start the backoff right away, so the tiles that are still waiting are skipped
	/// </summary>
	private (MapTileKey, byte[]?) Failed(MapTileKey tile)
	{
		Interlocked.Exchange(ref _skipUntilTicks, DateTime.UtcNow.Add(BackoffAfterFailure).Ticks);
		return (tile, null);
	}

	private async Task<(MapTileKey, byte[]?)> GetTileAsync(MapTileKey tile)
	{
		await _concurrency.WaitAsync();
		try
		{
			// A failed sibling already started the backoff
			if ( DateTime.UtcNow.Ticks < Interlocked.Read(ref _skipUntilTicks) )
			{
				return (tile, null);
			}

			var url = string.Format(System.Globalization.CultureInfo.InvariantCulture,
				TileUrlFormat, tile.Zoom, tile.X, tile.Y);
			using var response = await httpProvider.GetAsync(url, UserAgent)
				.WaitAsync(RequestTimeout);
			if ( response.StatusCode != HttpStatusCode.OK )
			{
				logger.LogInformation($"[OpenStreetMapTileClient] {response.StatusCode} for {url}");
				// Only a rate limit or server error says the server is struggling;
				// other statuses (e.g. 404) are specific to this tile
				return response.StatusCode == HttpStatusCode.TooManyRequests ||
					   ( int ) response.StatusCode >= 500
					? Failed(tile)
					: (tile, null);
			}

			var bytes = await response.Content.ReadAsByteArrayAsync().WaitAsync(RequestTimeout);
			return bytes.Length is 0 or > MaxTileBytes ? (tile, null) : (tile, bytes);
		}
		catch ( Exception exception ) when ( exception is HttpRequestException
			or TimeoutException or OperationCanceledException )
		{
			logger.LogInformation(
				$"[OpenStreetMapTileClient] offline or timeout, map is skipped: {exception.Message}");
			return Failed(tile);
		}
		finally
		{
			_concurrency.Release();
		}
	}
}
