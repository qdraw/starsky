using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;
using static starskytest.starsky.foundation.heifdecode.HevcHandWrittenStreams;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class SpsTest
{
	[TestMethod]
	public void Sps_SeparateColourPlane_HasNoChromaAndIsNotSupported()
	{
		var sps = Sps.Parse(SpsBytes(3, true));
		Assert.AreEqual(0, sps.ChromaArrayType);
		Assert.ThrowsExactly<NotSupportedException>(() => sps.EnsureSupported());
	}

	[TestMethod]
	[DataRow(8, 0)] // luma pcm bit depth 9 > 8
	[DataRow(0, 8)] // chroma pcm bit depth 9 > 8
	public void Sps_PcmBitDepthAboveSampleDepth_IsRejected(int luma, int chroma)
	{
		var bytes = SpsBytes(pcm: ( luma, chroma, 0, 0 ));
		Assert.ThrowsExactly<InvalidDataException>(() => Sps.Parse(bytes));
	}

	[TestMethod]
	public void Sps_PcmBlockLargerThanCtb_IsRejected()
	{
		// 16x16 CTBs, 32x32 pcm blocks
		var bytes = SpsBytes(log2DiffCb: 1, log2DiffTb: 2, pcm: ( 7, 7, 0, 2 ));
		Assert.ThrowsExactly<InvalidDataException>(() => Sps.Parse(bytes));
	}

	[TestMethod]
	public void Sps_ValidPcm_Parses()
	{
		Assert.IsTrue(Sps.Parse(SpsBytes(pcm: ( 7, 7, 0, 1 ))).PcmEnabled);
	}
}
