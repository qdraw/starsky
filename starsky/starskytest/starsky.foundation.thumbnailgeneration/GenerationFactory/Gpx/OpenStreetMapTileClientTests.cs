using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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
	public async Task GetTilesAsync_OneMissing_ReturnsNull_AndBacksOff()
	{
		var provider = new FakeIHttpProvider(new Dictionary<string, HttpContent>
		{
			{ Url(Tile1), new ByteArrayContent([1, 2]) }
		});
		var client = new OpenStreetMapTileClient(provider, new FakeIWebLogger());

		Assert.IsNull(await client.GetTilesAsync([Tile1, Tile2]));

		// Second call must not touch the network
		var calls = provider.UrlCalled.Count;
		Assert.IsNull(await client.GetTilesAsync([Tile1]));
		Assert.HasCount(calls, provider.UrlCalled);
	}

	[TestMethod]
	public async Task GetTilesAsync_Empty_ReturnsNull()
	{
		var client = new OpenStreetMapTileClient(new FakeIHttpProvider(), new FakeIWebLogger());

		Assert.IsNull(await client.GetTilesAsync([]));
	}
}
