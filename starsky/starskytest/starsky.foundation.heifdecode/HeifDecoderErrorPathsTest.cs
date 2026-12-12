using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>Grid tiles that do not match and a broken alpha plane</summary>
[TestClass]
public sealed class HeifDecoderErrorPathsTest
{
	/// <summary>A second stream with another size than the 72x56 tile</summary>
	private static (byte[] HvcC, byte[] Sample, int Width, int Height) OtherTile()
	{
		var nals = SyntheticHevc.SplitAnnexB(
			HevcReconstructionStreams.All.First(s => s.Name == "R1Ctb64").Stream());
		var sets = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) is >= 32 and <= 34)
			.Select(n => (Type: ( n[0] >> 1 ) & 0x3F, Data: n)).ToArray();
		var slices = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) < 32);
		var hvcc = SyntheticHeif.HvcC(4, 8, 1, sets);
		var sample = SyntheticHevc.LengthPrefixed(slices);
		var picture = HevcPicture.Parse(new HevcConfig(1, 0, 1, 8, 8, 4, []),
			SyntheticHevc.LengthPrefixed(nals));
		return (hvcc, sample, picture.Sps.OutputWidth, picture.Sps.OutputHeight);
	}

	[TestMethod]
	public void Decode_GridTilesOfDifferentSizes_AreRejectedWithTheirOwnException()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var (otherHvcc, otherSample, otherWidth, otherHeight) = OtherTile();
		Assert.AreNotEqual(56, otherHeight);

		var heif = new SyntheticHeif { Primary = 10 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		var otherIspe = heif.AddProperty(SyntheticHeif.Ispe(( uint ) otherWidth, ( uint ) otherHeight));
		var otherHvccIndex = heif.AddProperty(otherHvcc);
		heif.AddItem(1, "hvc1", sample, true, 0, ispe, hvccIndex);
		heif.AddItem(2, "hvc1", otherSample, true, 0, otherIspe, otherHvccIndex);
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(144, 56));
		heif.AddItem(10, "grid", SyntheticHeif.Grid(1, 2, 144, 56), false, 1, gridIspe);
		heif.AddReference("dimg", 10, 1, 2);

		// thrown by a parallel tile: not wrapped in an AggregateException
		Assert.ThrowsExactly<InvalidDataException>(() => HeifDecoder.Decode(heif.Build()));
	}

	[TestMethod]
	public void Decode_GridLargerThanItsTiles_IsRejected()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif { Primary = 10 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, true, 0, ispe, hvccIndex);
		heif.AddItem(2, "hvc1", sample, true, 0, ispe, hvccIndex);
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(200, 56));
		heif.AddItem(10, "grid", SyntheticHeif.Grid(1, 2, 200, 56), false, 1, gridIspe);
		heif.AddReference("dimg", 10, 1, 2);

		Assert.ThrowsExactly<InvalidDataException>(() => HeifDecoder.Decode(heif.Build()));
	}

	[TestMethod]
	public void Decode_BrokenAlphaPlane_StillDecodesThePicture()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		var auxc = heif.AddProperty(SyntheticHeif.AuxC("urn:mpeg:hevc:2015:auxid:1"));
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		heif.AddItem(2, "hvc1", sample[..10], true, 0, ispe, hvccIndex, auxc);
		heif.AddReference("auxl", 2, 1);

		var image = HeifDecoder.Decode(heif.Build());

		Assert.AreEqual(72, image.Width);
		Assert.IsNull(image.Alpha);
	}
}
