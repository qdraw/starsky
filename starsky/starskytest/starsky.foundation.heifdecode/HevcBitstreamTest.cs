using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcBitstreamTest
{
	[TestMethod]
	public void BitReader_ReadsBitsMsbFirst()
	{
		var r = new BitReader([0b1010_0101, 0xFF, 0x00]);
		Assert.AreEqual(1, r.ReadBit());
		Assert.AreEqual(0u, r.ReadBits(1));
		Assert.AreEqual(0b1001_01u, r.ReadBits(6));
		Assert.IsTrue(r.IsByteAligned);
		Assert.AreEqual(0xFF00u, r.ReadBits(16));
		Assert.AreEqual(0L, r.BitsLeft);
		Assert.AreEqual(3, r.BytePosition);
	}

	[TestMethod]
	public void BitReader_Reads32Bits()
	{
		Assert.AreEqual(0xDEADBEEFu, new BitReader([0xDE, 0xAD, 0xBE, 0xEF]).ReadBits(32));
	}

	[TestMethod]
	[DataRow(new byte[] { 0b1000_0000 }, 0)]
	[DataRow(new byte[] { 0b0100_0000 }, 1)]
	[DataRow(new byte[] { 0b0110_0000 }, 2)]
	[DataRow(new byte[] { 0b0010_0000 }, 3)]
	[DataRow(new byte[] { 0b0010_1000 }, 4)]
	[DataRow(new byte[] { 0b0001_1100 }, 13)]
	public void BitReader_ReadUe(byte[] bytes, int expected)
	{
		Assert.AreEqual(expected, new BitReader(bytes).ReadUe());
	}

	[TestMethod]
	[DataRow(0, 0)]
	[DataRow(1, 1)]
	[DataRow(2, -1)]
	[DataRow(3, 2)]
	[DataRow(4, -2)]
	public void BitReader_ReadSe_MapsCodeNumbers(int codeNumber, int expected)
	{
		var bytes = new BitWriter().Ue(codeNumber).Trailing().ToArray();
		Assert.AreEqual(expected, new BitReader(bytes).ReadSe());
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(7)]
	[DataRow(65535)]
	[DataRow(int.MaxValue - 1)]
	public void BitWriterAndReader_UeRoundTrip(int value)
	{
		var bytes = new BitWriter().Ue(value).Trailing().ToArray();
		Assert.AreEqual(value, new BitReader(bytes).ReadUe());
	}

	[TestMethod]
	public void BitReader_PastTheEnd_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => new BitReader([]).ReadBit());
		Assert.ThrowsExactly<InvalidDataException>(() => new BitReader([0xFF]).ReadBits(9));
		Assert.ThrowsExactly<InvalidDataException>(() => new BitReader([0xFF]).Skip(9));
		Assert.ThrowsExactly<InvalidDataException>(() => new BitReader([0xFF]).ReadBits(33));
	}

	[TestMethod]
	public void BitReader_RunawayExpGolomb_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => new BitReader(new byte[8]).ReadUe());
		Assert.ThrowsExactly<InvalidDataException>(() =>
			new BitReader([0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF]).ReadUe());
	}

	[TestMethod]
	public void BitReader_RangeChecks()
	{
		var bytes = new BitWriter().Ue(10).Se(-9).Trailing().ToArray();
		var r = new BitReader(bytes);
		Assert.ThrowsExactly<InvalidDataException>(() => r.ReadUe(9, "value"));
		Assert.ThrowsExactly<InvalidDataException>(() => r.ReadSe(-8, 8, "value"));
	}

	[TestMethod]
	public void NalHeader_ParsesFields()
	{
		// type 33 (SPS), layer 0, temporal id plus 1 = 1
		var header = NalHeader.Parse([0x42, 0x01, 0xAA]);
		Assert.AreEqual(33, header.Type);
		Assert.AreEqual(0, header.LayerId);
		Assert.AreEqual(0, header.TemporalId);

		// type 19 (IDR_W_RADL), layer 33, temporal id plus 1 = 3
		header = NalHeader.Parse(SyntheticHevc.Nal(19, [1], 33, 3));
		Assert.AreEqual(19, header.Type);
		Assert.AreEqual(33, header.LayerId);
		Assert.AreEqual(2, header.TemporalId);
		Assert.IsTrue(header.IsIdr);
		Assert.IsTrue(header.IsIrap);
		Assert.IsTrue(header.IsSlice);
	}

	[TestMethod]
	[DataRow(0, true, false)]
	[DataRow(9, true, false)]
	[DataRow(10, false, false)]
	[DataRow(16, true, true)]
	[DataRow(21, true, true)]
	[DataRow(22, false, true)]
	[DataRow(23, false, true)]
	[DataRow(32, false, false)]
	public void NalHeader_Classification(int type, bool isSlice, bool isIrap)
	{
		var header = new NalHeader(type, 0, 0);
		Assert.AreEqual(isSlice, header.IsSlice);
		Assert.AreEqual(isIrap, header.IsIrap);
	}

	[TestMethod]
	public void NalHeader_Invalid_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => NalHeader.Parse([0x42]));
		Assert.ThrowsExactly<InvalidDataException>(() => NalHeader.Parse([0xC2, 0x01]));
		Assert.ThrowsExactly<InvalidDataException>(() => NalHeader.Parse([0x42, 0x00]));
	}

	[TestMethod]
	public void Rbsp_RemovesEmulationPrevention_AndRecordsPositions()
	{
		// payload: 00 00 03 01 | 00 00 03 00 00 03 | 05
		byte[] nal = [0x42, 0x01, 0, 0, 3, 1, 0, 0, 3, 0, 0, 3, 5];
		var rbsp = Rbsp.FromNal(nal);
		Assert.AreSequenceEqual(new byte[] { 0, 0, 1, 0, 0, 0, 0, 5 }, rbsp.Data);
		Assert.AreSequenceEqual(new[] { 2, 6, 9 }, rbsp.RemovedPositions);
	}

	[TestMethod]
	public void Rbsp_ThreeThatIsNotAfterTwoZeros_IsKept()
	{
		byte[] nal = [0x42, 0x01, 0, 3, 0, 3, 7];
		var rbsp = Rbsp.FromNal(nal);
		Assert.AreSequenceEqual(new byte[] { 0, 3, 0, 3, 7 }, rbsp.Data);
		Assert.IsEmpty(rbsp.RemovedPositions);
	}

	[TestMethod]
	public void Rbsp_EscapeRoundTrip()
	{
		var payload = Enumerable.Range(0, 200).Select(i => ( byte ) ( i % 4 < 2 ? 0 : i % 4 )).ToArray();
		var nal = SyntheticHevc.Nal(1, payload);
		Assert.IsGreaterThan(payload.Length + 2, nal.Length);
		Assert.AreSequenceEqual(payload, Rbsp.FromNal(nal).Data);
	}
}
