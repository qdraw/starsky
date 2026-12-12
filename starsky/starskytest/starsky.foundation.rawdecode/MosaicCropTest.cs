using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>MosaicCrop: window checks and cell means</summary>
[TestClass]
public sealed class MosaicCropTest
{
	[TestMethod]
	public void MosaicCrop_WithValuesNearIntMax_IsNotInside()
	{
		Assert.IsFalse(MosaicCrop.IsSmallerWindow(int.MaxValue, 0, int.MaxValue, 10, 100, 100));
	}

	[TestMethod]
	public void MeanPerCell_OfAnEmptyRegion_IsNull()
	{
		Assert.IsNull(MosaicCrop.MeanPerCell(new ushort[16], 4, 2, 2, 2, 2));
	}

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
}
