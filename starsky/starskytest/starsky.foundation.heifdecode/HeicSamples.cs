using System.Collections.Generic;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>
///     Small HEIC/HEIF files built in memory (a 72x56 8-bit 4:2:0 tile): a single image, a
///     cropped grid, an image with an auxiliary alpha plane and a rotated one. They run the
///     same tests as phone files would, without private files or an environment variable.
/// </summary>
internal static class HeicSamples
{
	private const int TileWidth = 72;
	private const int TileHeight = 56;

	public static List<(string Name, byte[] File)> All() =>
	[
		( "single", Single() ),
		( "grid", Grid() ),
		( "alpha", WithAlpha() ),
		( "rotated", Single(SyntheticHeif.Irot(1)) )
	];

	private static byte[] Single(params byte[][] extraProperties)
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var props = new List<PropRef>
		{
			heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight)), heif.AddProperty(hvcc)
		};
		foreach ( var extra in extraProperties )
		{
			props.Add(new PropRef(heif.AddProperty(extra)));
		}

		heif.AddItem(1, "hvc1", sample, false, 0, [.. props]);
		return heif.Build();
	}

	private static byte[] Grid()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif { Primary = 10 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, true, 0, ispe, hvccIndex);
		heif.AddItem(2, "hvc1", sample, true, 0, ispe, hvccIndex);
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(( 2 * TileWidth ) - 8, TileHeight));
		heif.AddItem(10, "grid", SyntheticHeif.Grid(1, 2, ( 2 * TileWidth ) - 8, TileHeight), false, 1,
			gridIspe);
		heif.AddReference("dimg", 10, 1, 2);
		return heif.Build();
	}

	private static byte[] WithAlpha()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		var auxc = heif.AddProperty(SyntheticHeif.AuxC("urn:mpeg:hevc:2015:auxid:1"));
		heif.AddItem(2, "hvc1", sample, true, 0, ispe, hvccIndex, auxc);
		heif.AddReference("auxl", 2, 1);
		return heif.Build();
	}
}
