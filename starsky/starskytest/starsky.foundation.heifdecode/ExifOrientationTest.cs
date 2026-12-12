using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class ExifOrientationTest
{
	private static byte[] Tiff(string order, byte[] ifd, uint ifdOffset = 8)
	{
		var little = order == "II";
		byte[] U32(uint v) => little
			? [( byte ) v, ( byte ) ( v >> 8 ), ( byte ) ( v >> 16 ), ( byte ) ( v >> 24 )]
			: SyntheticHeif.U32(v);
		return SyntheticHeif.Concat([0, 0, 0, 0], SyntheticHeif.Ascii(order), [42, 0], U32(ifdOffset), ifd);
	}

	private static byte[] Entry(ushort tag, ushort value) =>
		[( byte ) tag, ( byte ) ( tag >> 8 ), 3, 0, 1, 0, 0, 0, ( byte ) value, ( byte ) ( value >> 8 ), 0, 0];

	private static byte[] Ifd(ushort count, params byte[][] entries) =>
		SyntheticHeif.Concat([( byte ) count, ( byte ) ( count >> 8 )], SyntheticHeif.Concat(entries));

	[TestMethod]
	public void ExifOrientation_OtherTagFirst_FindsOrientation()
	{
		var item = Tiff("II", Ifd(2, Entry(0x0100, 7), Entry(0x0112, 6)));
		Assert.AreEqual(6, ExifOrientation.Parse(item));
	}

	[TestMethod]
	public void ExifOrientation_IfdCountLargerThanTheItem_StopsAtTheEnd()
	{
		var item = Tiff("II", Ifd(3, Entry(0x0100, 7)));
		Assert.IsNull(ExifOrientation.Parse(item));
	}

	[TestMethod]
	public void ExifOrientation_EmptyIfd_ReturnsNull()
	{
		Assert.IsNull(ExifOrientation.Parse(Tiff("II", Ifd(0), 8).Concat(new byte[4]).ToArray()));
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(9)]
	public void ExifOrientation_ValueOutOfRange_ReturnsNull(int value)
	{
		Assert.IsNull(ExifOrientation.Parse(Tiff("II", Ifd(1, Entry(0x0112, ( ushort ) value)))));
	}

	[TestMethod]
	[DataRow("IM")]
	[DataRow("MI")]
	[DataRow("XX")]
	public void ExifOrientation_UnknownByteOrder_ReturnsNull(string order)
	{
		var item = SyntheticHeif.Concat([0, 0, 0, 0], SyntheticHeif.Ascii(order), [42, 0, 0, 0, 0, 0, 0, 8],
			Ifd(1, Entry(0x0112, 6)));
		Assert.IsNull(ExifOrientation.Parse(item));
	}

	[TestMethod]
	public void ExifOrientation_IfdOffsetOutsideTheItem_ReturnsNull()
	{
		Assert.IsNull(ExifOrientation.Parse(Tiff("II", [], 100)));
	}
}
