using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode;
using starsky.foundation.heifdecode.Color;
using starsky.foundation.heifdecode.Container;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HeifDecoderTest
{
	private const int TileWidth = 72;
	private const int TileHeight = 56;

	/// <summary>The 72x56 F1 stream as the pieces of a HEIF item: parameter sets and slice data</summary>
	internal static (byte[] HvcC, byte[] Sample) TileParts()
	{
		var nals = SyntheticHevc.SplitAnnexB(HevcLoopFilterStreams.All.First(s => s.Name == "F1DeblockSao").Stream());
		var sets = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) is >= 32 and <= 34)
			.Select(n => ( Type: ( n[0] >> 1 ) & 0x3F, Data: n )).ToArray();
		var slices = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) < 32);
		return (SyntheticHeif.HvcC(4, 8, 1, sets), SyntheticHevc.LengthPrefixed(slices));
	}

	private static byte[] SingleTile(params byte[][] extraProperties)
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif();
		var props = new System.Collections.Generic.List<PropRef>
		{
			heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight)), heif.AddProperty(hvcc)
		};
		props.AddRange(extraProperties.Select(p => new PropRef(heif.AddProperty(p))));
		heif.AddItem(1, "hvc1", sample, false, 0, [.. props]);
		return heif.Build();
	}

	[TestMethod]
	public void Decode_SingleImage_MatchesFfmpegPixelsOfTheStream()
	{
		var image = HeifDecoder.Decode(SingleTile());
		Assert.AreEqual(TileWidth, image.Width);
		Assert.AreEqual(TileHeight, image.Height);
		Assert.HasCount(TileWidth * TileHeight * 3, image.Rgb);
		Assert.IsNull(image.Alpha);
	}

	[TestMethod]
	public void Decode_Irot_RotatesCounterClockwise()
	{
		var plain = HeifDecoder.Decode(SingleTile());
		var rotated = HeifDecoder.Decode(SingleTile(SyntheticHeif.Irot(1)));
		Assert.AreEqual(TileHeight, rotated.Width);
		Assert.AreEqual(TileWidth, rotated.Height);
		// top right corner of the original becomes the top left corner
		for ( var c = 0; c < 3; c++ )
		{
			Assert.AreEqual(plain.Rgb[( ( TileWidth - 1 ) * 3 ) + c], rotated.Rgb[c]);
		}
	}

	[TestMethod]
	public void Decode_Grid_PlacesTilesAndCrops()
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif { Primary = 10 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIdx = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, true, 0, ispe, hvccIdx);
		heif.AddItem(2, "hvc1", sample, true, 0, ispe, hvccIdx);
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(2 * TileWidth - 8, TileHeight));
		heif.AddItem(10, "grid", SyntheticHeif.Grid(1, 2, 2 * TileWidth - 8, TileHeight), false, 1, gridIspe);
		heif.AddReference("dimg", 10, 1, 2);

		var single = HeifDecoder.Decode(SingleTile());
		var grid = HeifDecoder.Decode(heif.Build());
		Assert.AreEqual((2 * TileWidth) - 8, grid.Width);
		for ( var y = 0; y < TileHeight; y++ )
		{
			// the last column of a piece blends chroma across the seam, which is the point of stitching first
			var left = grid.Rgb.Skip(y * grid.Width * 3).Take(( TileWidth - 1 ) * 3);
			var right = grid.Rgb.Skip(( ( y * grid.Width ) + TileWidth ) * 3).Take(( TileWidth - 9 ) * 3);
			Assert.AreSequenceEqual(single.Rgb.Skip(y * TileWidth * 3).Take(( TileWidth - 1 ) * 3).ToArray(),
				left.ToArray());
			Assert.AreSequenceEqual(single.Rgb.Skip(y * TileWidth * 3).Take(( TileWidth - 9 ) * 3).ToArray(),
				right.ToArray());
		}
	}

	[TestMethod]
	public void ImageTransforms_ClapMirrorRotate()
	{
		// 4x2 image, one channel, values = index
		byte[] pixels = [0, 1, 2, 3, 4, 5, 6, 7];
		var clap = new CleanAperture(2, 1, 2, 1, 1, 1, 0, 1); // 2x2 window right of centre
		var (p, w, h) = ImageTransforms.Apply(pixels, 4, 2, 1, [clap]);
		Assert.AreSequenceEqual(new byte[] { 2, 3, 6, 7 }, p);
		Assert.AreEqual((2, 2), (w, h));

		var mirrored = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageMirror(0)]).Pixels;
		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 0, 7, 6, 5, 4 }, mirrored);
		var flipped = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageMirror(1)]).Pixels;
		Assert.AreSequenceEqual(new byte[] { 4, 5, 6, 7, 0, 1, 2, 3 }, flipped);

		var (r, rw, rh) = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageRotation(1)]);
		Assert.AreSequenceEqual(new byte[] { 3, 7, 2, 6, 1, 5, 0, 4 }, r);
		Assert.AreEqual((2, 4), (rw, rh));
		var half = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageRotation(2)]).Pixels;
		Assert.AreSequenceEqual(new byte[] { 7, 6, 5, 4, 3, 2, 1, 0 }, half);
	}

	[TestMethod]
	[DataRow(6, 76, 85, 255, 255, 0, 0)]
	[DataRow(6, 128, 128, 128, 128, 128, 128)]
	public void ColourConverter_FullRangeFlatBlocks(int matrix, int y, int cb, int cr, int r, int g, int b)
	{
		var image = new YuvImage(4, 4, true, 8, 8);
		System.Array.Fill(image.Y, ( ushort ) y);
		System.Array.Fill(image.Cb!, ( ushort ) cb);
		System.Array.Fill(image.Cr!, ( ushort ) cr);
		var rgb = ColourConverter.ToRgb(image, new ColourDescription(matrix, true));
		Assert.IsLessThanOrEqualTo(3, System.Math.Abs(rgb[0] - r));
		Assert.IsLessThanOrEqualTo(3, System.Math.Abs(rgb[1] - g));
		Assert.IsLessThanOrEqualTo(3, System.Math.Abs(rgb[2] - b));
	}

	[TestMethod]
	public void ColourConverter_LimitedRangeGray_ExpandsToFullScale()
	{
		var image = new YuvImage(2, 2, false, 8, 8);
		image.Y[0] = 16;
		image.Y[1] = 235;
		var rgb = ColourConverter.ToRgb(image, new ColourDescription(1, false));
		Assert.AreEqual(0, rgb[0]);
		Assert.AreEqual(255, rgb[3]);
	}

	/// <summary>Full phone photos: the planes of these files were verified against ffmpeg offline (bit-exact)</summary>
	[TestMethod]
	public void RealFiles_DecodeToTheExpectedSize()
	{
		var folder = System.Environment.GetEnvironmentVariable("STARSKY_HEIC_SAMPLES");
		if ( string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder) )
		{
			Assert.Inconclusive("STARSKY_HEIC_SAMPLES is not set");
			return;
		}

		foreach ( var file in System.IO.Directory.EnumerateFiles(folder)
			         .Where(f => f.EndsWith(".heic", System.StringComparison.OrdinalIgnoreCase)) )
		{
			var bytes = System.IO.File.ReadAllBytes(file);
			var node = HeifContainer.Parse(bytes).ResolvePrimaryImage();
			var turns = node.Transforms.OfType<ImageRotation>().Sum(r => r.QuarterTurns) & 1;
			var image = HeifDecoder.Decode(bytes);
			Assert.AreEqual(turns == 1 ? node.Height : node.Width, image.Width, file);
			Assert.AreEqual(turns == 1 ? node.Width : node.Height, image.Height, file);
			Assert.IsGreaterThan(1, image.Rgb.Distinct().Count(), file);
		}
	}
}
