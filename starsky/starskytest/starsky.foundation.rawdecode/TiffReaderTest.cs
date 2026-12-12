using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Tiff;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>TiffReader and TiffIfd: value types, limits and malformed input</summary>
[TestClass]
public sealed class TiffReaderTest
{
	private static TiffIfd Ifd(params Entry[] entries)
	{
		var tiff = new SyntheticTiff();
		var bytes = tiff.Finish(tiff.WriteIfd(entries.ToList()));
		var reader = new TiffReader(bytes);
		return reader.ReadIfdAt(reader.U32(4));
	}

	[TestMethod]
	public void Ascii_TooLong_IsEmptyAndWithoutTerminatorIsKept()
	{
		var ifd = Ifd(new Entry(271, 2, 5000, new byte[5000]),
			new Entry(272, 2, 5, "  abc"u8.ToArray()));
		Assert.AreEqual(string.Empty, ifd.Ascii(271));
		Assert.AreEqual("abc", ifd.Ascii(272));
	}

	[TestMethod]
	public void Doubles_OfTypeDouble_AreReadInBothByteOrders()
	{
		var little = BitConverter.GetBytes(0.5);
		Assert.AreEqual(0.5, Ifd(new Entry(300, 12, 1, little)).Doubles(300)![0]);

		var tiff = new SyntheticTiff(bigEndian: true);
		var bytes = tiff.Finish(tiff.WriteIfd([new Entry(300, 12, 1, little)]));
		var reader = new TiffReader(bytes);
		Assert.AreEqual(0.5, reader.ReadIfdAt(reader.U32(4)).Doubles(300)![0]);
	}

	[TestMethod]
	public void ImplausibleCounts_Throw()
	{
		var huge = new Entry(300, 4, 20_000_000, [0, 0, 0, 0]);
		var ifd = Ifd(huge);
		Assert.ThrowsExactly<InvalidDataException>(() => ifd.UInts(300));
		Assert.ThrowsExactly<InvalidDataException>(() => ifd.Doubles(300));

		var file = new byte[64];
		file[0] = file[1] = ( byte ) 'I';
		file[2] = 42;
		file[4] = 8;
		file[8] = 0xD0;
		file[9] = 0x07; // 2000 entries
		var reader = new TiffReader(file);
		Assert.ThrowsExactly<InvalidDataException>(() => reader.ReadIfdAt(8));
	}

	[TestMethod]
	public void Values_OfEveryIntegerType_AreRead()
	{
		var ifd = Ifd(
			new Entry(300, 8, 1, BitConverter.GetBytes(( short ) -2)),
			new Entry(301, 1, 2, [7, 9]),
			new Entry(302, 9, 1, BitConverter.GetBytes(70000)),
			new Entry(303, 13, 1, BitConverter.GetBytes(5u)));
		Assert.AreEqual(65534u, ifd.UInt(300, 0));
		Assert.AreSequenceEqual(new uint[] { 7, 9 }, ifd.UInts(301)!);
		Assert.AreEqual(70000u, ifd.UInt(302, 0));
		Assert.AreEqual(5u, ifd.UInt(303, 0));
		Assert.AreEqual(3u, ifd.UInt(999, 3));
	}

	[TestMethod]
	public void Doubles_OfEveryNumericType_AreConverted()
	{
		byte[] Rational(int a, int b) => [.. BitConverter.GetBytes(a), .. BitConverter.GetBytes(b)];
		var ifd = Ifd(
			new Entry(300, 5, 1, Rational(3, 0)),
			new Entry(301, 5, 1, Rational(3, 2)),
			new Entry(302, 10, 1, Rational(-3, 0)),
			new Entry(303, 10, 1, Rational(-3, 2)),
			new Entry(304, 11, 1, BitConverter.GetBytes(1.5f)),
			new Entry(305, 8, 1, BitConverter.GetBytes(( short ) -5)),
			new Entry(306, 9, 1, BitConverter.GetBytes(-7)),
			new Entry(307, 1, 1, [200]));
		Assert.AreEqual(0, ifd.Doubles(300)![0]);
		Assert.AreEqual(1.5, ifd.Doubles(301)![0]);
		Assert.AreEqual(0, ifd.Doubles(302)![0]);
		Assert.AreEqual(-1.5, ifd.Doubles(303)![0]);
		Assert.AreEqual(1.5, ifd.Doubles(304)![0]);
		Assert.AreEqual(-5, ifd.Doubles(305)![0]);
		Assert.AreEqual(-7, ifd.Doubles(306)![0]);
		Assert.AreEqual(200, ifd.Doubles(307)![0]);
	}

	[TestMethod]
	public void TiffReader_ReadBeforeTheStart_Throws()
	{
		var reader = TiffReader.ForMakerNote(new byte[16], true);
		Assert.ThrowsExactly<InvalidDataException>(() => reader.U16(-1));
		Assert.ThrowsExactly<InvalidDataException>(() => reader.U16(15));
	}
}
