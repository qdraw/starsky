using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SkiaSharp;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

namespace starskytest.FakeMocks;

public class FakeIOpenStreetMapTileClient(bool online = true) : IOpenStreetMapTileClient
{
	public int CallCount { get; private set; }
	public List<MapTileKey> LastRequest { get; private set; } = [];

	public Task<Dictionary<MapTileKey, byte[]>?> GetTilesAsync(
		IReadOnlyCollection<MapTileKey> tiles)
	{
		CallCount++;
		LastRequest = tiles.ToList();
		if ( !online )
		{
			return Task.FromResult<Dictionary<MapTileKey, byte[]>?>(null);
		}

		var png = CreateSolidPng(SKColors.Green);
		return Task.FromResult<Dictionary<MapTileKey, byte[]>?>(
			tiles.ToDictionary(p => p, _ => png));
	}

	public static byte[] CreateSolidPng(SKColor color)
	{
		using var bitmap = new SKBitmap(256, 256);
		bitmap.Erase(color);
		using var image = SKImage.FromBitmap(bitmap);
		using var data = image.Encode(SKEncodedImageFormat.Png, 100);
		using var stream = new MemoryStream();
		data.SaveTo(stream);
		return stream.ToArray();
	}
}
