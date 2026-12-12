using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode;
using starsky.foundation.heifdecode.Color;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcChroma422Test
{
	private const int Width = 72;
	private const int Height = 56;

	[TestMethod]
	public void Streams_MatchFfmpegBitExact()
	{
		foreach ( var (name, md5, filtered, stream) in HevcChroma422Streams.All )
		{
			var picture = HevcReconstructionTest.PictureOf(stream());
			Assert.AreEqual(2, picture.Sps.ChromaFormatIdc, name);
			var frame = filtered ? HevcFrameDecoder.Decode(picture) : HevcFrameDecoder.DecodeUnfiltered(picture);
			Assert.AreEqual(md5, HevcReconstructionTest.Md5Of(frame, picture.Sps), name);
		}
	}

	[TestMethod]
	public void Planes_AreHalfAsWideAndFullHeight()
	{
		var picture = HevcReconstructionTest.PictureOf(HevcChroma422Streams.All[0].Stream());
		var frame = HevcFrameDecoder.DecodeUnfiltered(picture);
		Assert.AreEqual(Width / 2, frame.Widths[1]);
		Assert.AreEqual(Height, frame.Heights[1]);
		var image = YuvImage.FromFrame(frame, picture.Sps);
		Assert.AreEqual(1, image.ChromaSubHeight);
		Assert.AreEqual(Height, image.ChromaHeight);
	}

	[TestMethod]
	public void Decode_Heif422_ReturnsAnRgbImage()
	{
		var nals = SyntheticHevc.SplitAnnexB(HevcChroma422Streams.All.First(s => s.Name == "Lossless").Stream());
		var sets = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) is >= 32 and <= 34)
			.Select(n => ( Type: ( n[0] >> 1 ) & 0x3F, Data: n )).ToArray();
		var slices = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) < 32);
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(Width, Height));
		var hvcc = heif.AddProperty(SyntheticHeif.HvcC(4, 8, 2, sets));
		heif.AddItem(1, "hvc1", SyntheticHevc.LengthPrefixed(slices), false, 0, ispe, hvcc);

		var image = HeifDecoder.Decode(heif.Build());

		Assert.AreEqual(Width, image.Width);
		Assert.AreEqual(Height, image.Height);
		Assert.HasCount(Width * Height * 3, image.Rgb);
	}

	[TestMethod]
	public void Blit_Tiles422_KeepTheirChromaRows()
	{
		var canvas = new YuvImage(8, 4, true, 8, 8, 1);
		var tile = new YuvImage(4, 4, true, 8, 8, 1);
		for ( var i = 0; i < tile.Cb!.Length; i++ )
		{
			tile.Cb[i] = ( ushort ) ( 10 + i );
		}

		canvas.Blit(tile, 4, 0);

		// chroma is 2 wide and 4 high per tile: the second tile starts at chroma column 2
		Assert.AreEqual(4, canvas.ChromaWidth);
		Assert.AreEqual(4, canvas.ChromaHeight);
		Assert.AreEqual(10, canvas.Cb![2]);
		Assert.AreEqual(17, canvas.Cb[( 3 * 4 ) + 3]);
	}

	[TestMethod]
	public void Blit_MixedChromaHeights_AreNotSupported()
	{
		var canvas = new YuvImage(8, 8, true, 8, 8);
		var tile = new YuvImage(4, 4, true, 8, 8, 1);
		Assert.ThrowsExactly<System.NotSupportedException>(() => canvas.Blit(tile, 0, 0));
	}
}
