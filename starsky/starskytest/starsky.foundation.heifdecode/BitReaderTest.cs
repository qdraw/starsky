using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class BitReaderTest
{
	[TestMethod]
	public void BitReader_BitPosition_FollowsReads()
	{
		var reader = new BitReader([0xFF, 0x00]);
		Assert.AreEqual(0L, reader.BitPosition);
		reader.ReadBits(5);
		Assert.AreEqual(5L, reader.BitPosition);
	}

	[TestMethod]
	public void BitReader_ReadUe_ValueBeyondInt_IsRejected()
	{
		// 31 zeros, the 1 and 31 ones: 2^31 - 1 + 2^31 - 1
		var reader = new BitReader([0x00, 0x00, 0x00, 0x01, 0xFF, 0xFF, 0xFF, 0xFE]);
		Assert.ThrowsExactly<InvalidDataException>(() => reader.ReadUe());
	}
}
