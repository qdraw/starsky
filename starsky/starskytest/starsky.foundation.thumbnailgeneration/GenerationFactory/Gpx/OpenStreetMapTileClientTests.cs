using System.Collections.Generic;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.http.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

[TestClass]
public class OpenStreetMapTileClientTests
{
	private static readonly MapTileKey Tile1 = new(3, 4, 5);
	private static readonly MapTileKey Tile2 = new(3, 5, 5);

	private static string Url(MapTileKey k)
	{
		return $"https://tile.openstreetmap.org/{k.Zoom}/{k.X}/{k.Y}.png";
	}

	[TestMethod]
	public async Task GetTilesAsync_AllAvailable_ReturnsBytes()
	{
		var provider = new FakeIHttpProvider(new Dictionary<string, HttpContent>
		{
			{ Url(Tile1), new ByteArrayContent([1, 2]) },
			{ Url(Tile2), new ByteArrayContent([3]) }
		});
		var client = new OpenStreetMapTileClient(provider, new FakeIWebLogger());

		var result = await client.GetTilesAsync([Tile1, Tile2]);

		Assert.IsNotNull(result);
		Assert.HasCount(2, result);
		Assert.AreSequenceEqual(new byte[] { 1, 2 }, result[Tile1]);
	}

	[TestMethod]
	public async Task GetTilesAsync_OneMissing404_ReturnsNull_WithoutBackoff()
	{
		var provider = new FakeIHttpProvider(new Dictionary<string, HttpContent>
		{
			{ Url(Tile1), new ByteArrayContent([1, 2]) }
		});
		var client = new OpenStreetMapTileClient(provider, new FakeIWebLogger());

		// a 404 is specific to that tile, so it does not stop other maps
		Assert.IsNull(await client.GetTilesAsync([Tile2]));

		var result = await client.GetTilesAsync([Tile1]);
		Assert.IsNotNull(result);
		Assert.AreSequenceEqual(new byte[] { 1, 2 }, result[Tile1]);
	}

	[TestMethod]
	[DataRow(HttpStatusCode.TooManyRequests)]
	[DataRow(HttpStatusCode.InternalServerError)]
	[DataRow(HttpStatusCode.ServiceUnavailable)]
	public async Task GetTilesAsync_ServerStruggling_ReturnsNull_AndBacksOff(
		HttpStatusCode statusCode)
	{
		var provider = new StatusHttpProvider(statusCode);
		var client = new OpenStreetMapTileClient(provider, new FakeIWebLogger());

		Assert.IsNull(await client.GetTilesAsync([Tile1, Tile2]));

		// Second call must not touch the network
		var calls = provider.Calls;
		Assert.IsNull(await client.GetTilesAsync([Tile1]));
		Assert.AreEqual(calls, provider.Calls);
	}

	[TestMethod]
	public async Task GetTilesAsync_Empty_ReturnsNull()
	{
		var client = new OpenStreetMapTileClient(new FakeIHttpProvider(), new FakeIWebLogger());

		Assert.IsNull(await client.GetTilesAsync([]));
	}

	private sealed class ThrowingHttpProvider(System.Exception exception) : IHttpProvider
	{
		public Task<HttpResponseMessage> GetAsync(string requestUri, string? userAgent = null,
			bool followRedirects = true)
		{
			throw exception;
		}

		public Task<HttpResponseMessage> PostAsync(string requestUri, HttpContent? content,
			AuthenticationHeaderValue? authenticationHeaderValue = null)
		{
			throw exception;
		}
	}

	[TestMethod]
	public async Task GetTilesAsync_Offline_ReturnsNull_AndBacksOff()
	{
		var client = new OpenStreetMapTileClient(
			new ThrowingHttpProvider(new HttpRequestException("no network")),
			new FakeIWebLogger());

		Assert.IsNull(await client.GetTilesAsync([Tile1, Tile2]));
		// within the backoff nothing is requested, so a working client would not matter
		Assert.IsNull(await client.GetTilesAsync([Tile1]));
	}

	[TestMethod]
	public async Task GetTilesAsync_Timeout_ReturnsNull()
	{
		var client = new OpenStreetMapTileClient(
			new ThrowingHttpProvider(new TimeoutException()), new FakeIWebLogger());

		Assert.IsNull(await client.GetTilesAsync([Tile1]));
	}

	[TestMethod]
	public async Task GetTilesAsync_EmptyOrTooLargeBody_ReturnsNull()
	{
		var empty = new OpenStreetMapTileClient(new FakeIHttpProvider(
			new Dictionary<string, HttpContent> { { Url(Tile1), new ByteArrayContent([]) } }),
			new FakeIWebLogger());
		Assert.IsNull(await empty.GetTilesAsync([Tile1]));

		var large = new OpenStreetMapTileClient(new FakeIHttpProvider(
			new Dictionary<string, HttpContent>
			{
				{ Url(Tile1), new ByteArrayContent(new byte[OpenStreetMapTileClient.MaxTileBytes + 1]) }
			}), new FakeIWebLogger());
		Assert.IsNull(await large.GetTilesAsync([Tile1]));
	}

	[TestMethod]
	public async Task GetTilesAsync_Offline_StopsRequestingAfterFirstFailures()
	{
		var provider = new CountingThrowingHttpProvider();
		var client = new OpenStreetMapTileClient(provider, new FakeIWebLogger());

		var tiles = Enumerable.Range(0, 12).Select(x => new MapTileKey(5, x, 1)).ToList();
		Assert.IsNull(await client.GetTilesAsync(tiles));

		// two run at once; the rest sees the backoff
		Assert.IsLessThan(tiles.Count, provider.Calls);
	}

	private sealed class CountingThrowingHttpProvider : IHttpProvider
	{
		private int _calls;
		public int Calls => _calls;

		public async Task<HttpResponseMessage> GetAsync(string requestUri,
			string? userAgent = null, bool followRedirects = true)
		{
			System.Threading.Interlocked.Increment(ref _calls);
			await Task.Yield();
			throw new HttpRequestException("no network");
		}

		public Task<HttpResponseMessage> PostAsync(string requestUri, HttpContent? content,
			AuthenticationHeaderValue? authenticationHeaderValue = null)
		{
			throw new NotSupportedException();
		}
	}

	private sealed class StatusHttpProvider(HttpStatusCode statusCode) : IHttpProvider
	{
		private int _calls;
		public int Calls => _calls;

		public Task<HttpResponseMessage> GetAsync(string requestUri, string? userAgent = null,
			bool followRedirects = true)
		{
			System.Threading.Interlocked.Increment(ref _calls);
			return Task.FromResult(new HttpResponseMessage(statusCode));
		}

		public Task<HttpResponseMessage> PostAsync(string requestUri, HttpContent? content,
			AuthenticationHeaderValue? authenticationHeaderValue = null)
		{
			throw new NotSupportedException();
		}
	}
}
