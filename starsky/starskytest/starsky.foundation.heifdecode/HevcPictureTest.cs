using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;
using static starskytest.starsky.foundation.heifdecode.HevcHandWrittenStreams;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcPictureTest
{
	[TestMethod]
	public void HevcPicture_FirstSliceNotFirstInPicture_IsRejected()
	{
		var pps = SyntheticHevc.Nal(NalHeader.Pps, PpsBytes());
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ParsePicture(SpsNal, pps, SliceNal(2, 1, true)));
	}

	[TestMethod]
	public void HevcPicture_SlicesWithDifferentPps_AreRejected()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => ParsePicture(SpsNal,
			SyntheticHevc.Nal(NalHeader.Pps, PpsBytes()), SyntheticHevc.Nal(NalHeader.Pps, PpsBytes(3)),
			SliceNal(2, null, true), SliceNal(3, 1, true)));
	}

	[TestMethod]
	public void HevcPicture_TwoSlicesOfOnePps_Parse()
	{
		var picture = ParsePicture(SpsNal, SyntheticHevc.Nal(NalHeader.Pps, PpsBytes()),
			SliceNal(2, null, true), SliceNal(2, 1, true));
		Assert.HasCount(2, picture.Slices);
	}

	[TestMethod]
	public void HevcPicture_PpsWithOtherExtensions_IsNotSupported()
	{
		var pps = SyntheticHevc.Nal(NalHeader.Pps, PpsBytes(extension: ( true, false, false, 0 )));
		Assert.ThrowsExactly<NotSupportedException>(() => ParsePicture(SpsNal, pps, SliceNal(2, null, true)));
	}
}
