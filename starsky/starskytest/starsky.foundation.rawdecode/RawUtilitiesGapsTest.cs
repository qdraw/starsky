using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Codecs;
using global::starsky.foundation.rawdecode.Processing;
using global::starsky.foundation.rawdecode.Tiff;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Small helpers whose branches are not reached through a whole file</summary>
[TestClass]
public sealed class RawUtilitiesGapsTest
{
	[TestMethod]
	[DataRow(0, 0, 8, 8, true)]
	[DataRow(-1, 0, 8, 8, false)]
	[DataRow(0, -1, 8, 8, false)]
	[DataRow(9, 0, 8, 8, false)]
	[DataRow(0, 9, 8, 8, false)]
	[DataRow(0, 0, 0, 8, false)]
	[DataRow(0, 0, 8, 0, false)]
	[DataRow(0, 0, 16, 16, false)]
	[DataRow(0, 0, 16, 8, true)]
	[DataRow(0, 0, 8, 16, true)]
	public void MosaicCrop_IsSmallerWindow(int left, int top, int width, int height, bool expected) =>
		Assert.AreEqual(expected, MosaicCrop.IsSmallerWindow(left, top, width, height, 16, 16));

	[TestMethod]
	public void MosaicCrop_IsSmallerWindow_HonoursTheMinimumSize()
	{
		Assert.IsFalse(MosaicCrop.IsSmallerWindow(0, 0, 8, 8, 32, 32, 16));
		Assert.IsFalse(MosaicCrop.IsSmallerWindow(0, 0, 32, 8, 32, 32, 16));
		Assert.IsTrue(MosaicCrop.IsSmallerWindow(0, 0, 16, 16, 32, 32, 16));
	}

	[TestMethod]
	public void CameraProfiles_Find_PrefersTheModelOverTheBrand()
	{
		var exact = CameraProfiles.Find("Canon", "Canon EOS 5D Mark II");
		Assert.IsNotNull(exact);
		Assert.AreNotSame(CameraProfiles.Find("Canon", "Canon EOS 99"), exact);
		Assert.IsNotNull(CameraProfiles.Find("Canon", "Canon EOS 99"));
		Assert.IsNull(CameraProfiles.Find("No such make", "No such model"));
	}

	[TestMethod]
	public void CfaDetector_DetectWhiteLevel_KeepsTheNominalLevelWhenTheDataReachesIt()
	{
		Assert.AreEqual(1000, CfaDetector.DetectWhiteLevel([100, 1000], 1000, [0]));
		Assert.AreEqual(1000, CfaDetector.DetectWhiteLevel([], 1000, [0]));
		Assert.AreEqual(1000, CfaDetector.DetectWhiteLevel([100, 200], 1000, [0]));
	}

	[TestMethod]
	public void TiffReader_ReadBeforeTheStart_Throws()
	{
		var reader = TiffReader.ForMakerNote(new byte[16], true);
		Assert.ThrowsExactly<InvalidDataException>(() => reader.U16(-1));
		Assert.ThrowsExactly<InvalidDataException>(() => reader.U16(15));
	}

	[TestMethod]
	[DataRow(10, 10, 0)]
	[DataRow(10, 6, 1)]
	[DataRow(1 << 20, 1, 15)]
	public void Fuji_BitDiff(int value1, int value2, int expected) =>
		Assert.AreEqual(expected, FujiCompressedDecoder.BitDiff(value1, value2));

	[TestMethod]
	public void SonyArw1_OddRowCount_OnlyStoresTheEvenRows()
	{
		var data = new byte[128];
		var mosaic = SonyArw1Decoder.Decode(data, 16, 1, 3, 3);
		Assert.HasCount(3, mosaic);
	}
}
