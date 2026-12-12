using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcLoopFilterTest
{
	[TestMethod]
	public void FilteredPictures_MatchFfmpegBitExact()
	{
		foreach ( var (name, md5, stream) in HevcLoopFilterStreams.All )
		{
			var picture = HevcReconstructionTest.PictureOf(stream());
			var frame = HevcFrameDecoder.Decode(picture);
			Assert.AreEqual(md5, HevcReconstructionTest.Md5Of(frame, picture.Sps), name);
		}
	}

	[TestMethod]
	public void LoopFilters_ChangeThePicture()
	{
		var (_, _, stream) = HevcLoopFilterStreams.All.First(s => s.Name == "F1DeblockSao");
		var picture = HevcReconstructionTest.PictureOf(stream());
		var filtered = HevcReconstructionTest.Md5Of(HevcFrameDecoder.Decode(picture), picture.Sps);
		var unfiltered = HevcReconstructionTest.Md5Of(HevcFrameDecoder.DecodeUnfiltered(picture), picture.Sps);
		Assert.AreNotEqual(unfiltered, filtered);

		bool Uses(string name, int type)
		{
			var found = false;
			var pic = HevcReconstructionTest.PictureOf(HevcLoopFilterStreams.All.First(s => s.Name == name).Stream());
			PictureSyntaxParser.Parse(pic, ctu => found |= ctu.Sao?.TypeIdx.Any(t => t == type) == true);
			return found;
		}

		Assert.IsTrue(Uses("F7QpDeltaMinCb16", SaoParams.Edge));
		Assert.IsTrue(Uses("F9BandSao", SaoParams.Band));
	}
}
