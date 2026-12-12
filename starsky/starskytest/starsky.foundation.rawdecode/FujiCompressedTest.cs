using System.IO;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Codecs;
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class FujiCompressedTest
{
	private static readonly byte[] XTransPattern =
	[
		1, 0, 2, 1, 2, 0, 2, 1, 1, 0, 1, 1, 0, 1, 1, 2, 1, 1,
		1, 2, 0, 1, 0, 2, 0, 1, 1, 2, 1, 1, 2, 1, 1, 0, 1, 1
	];

	/// <summary>One block of 24x6 pixels: 16 byte header, block size table, then the coded data</summary>
	private static byte[] Stream(byte fill, int dataLength, byte lossless = 1, byte type = 16,
		byte bits = 12, int width = 24, int height = 6)
	{
		var header = new byte[16];
		header[0] = 0x49;
		header[1] = 0x53;
		header[2] = lossless;
		header[3] = type;
		header[4] = bits;
		header[5] = ( byte ) ( height >> 8 );
		header[6] = ( byte ) height;
		header[7] = 0x03; // rounded width 768
		header[8] = 0x00;
		header[9] = ( byte ) ( width >> 8 );
		header[10] = ( byte ) width;
		header[11] = 0x03; // block width 768
		header[12] = 0x00;
		header[13] = 1;
		header[14] = ( byte ) ( height / 6 >> 8 );
		header[15] = ( byte ) ( height / 6 );

		var table = new byte[16];
		table[0] = ( byte ) ( dataLength >> 24 );
		table[1] = ( byte ) ( dataLength >> 16 );
		table[2] = ( byte ) ( dataLength >> 8 );
		table[3] = ( byte ) dataLength;

		var data = new byte[dataLength];
		Array.Fill(data, fill);
		var all = new byte[16 + 16 + dataLength];
		header.CopyTo(all, 0);
		table.CopyTo(all, 16);
		data.CopyTo(all, 32);
		return all;
	}

	[TestMethod]
	public void ReadHeader_ValidHeader_IsParsed()
	{
		var header = FujiCompressedDecoder.ReadHeader(Stream(0xff, 100), 0);
		Assert.AreEqual(12, header.Bits);
		Assert.AreEqual(24, header.RawWidth);
		Assert.AreEqual(6, header.RawHeight);
		Assert.AreEqual(1, header.Blocks);
		Assert.IsTrue(header.Lossless);
	}

	[TestMethod]
	public void Decode_WithoutA6x6Layout_ThrowsInvalidData()
	{
		var stream = Stream(0xff, 100);
		var header = FujiCompressedDecoder.ReadHeader(stream, 0);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			FujiCompressedDecoder.Decode(stream, 0, stream.Length, header, [0, 1, 1, 2]));
	}

	[TestMethod]
	public void ReadHeader_Inconsistent_Throws()
	{
		// height 7 is not a multiple of six rows
		Assert.ThrowsExactly<InvalidDataException>(() =>
			FujiCompressedDecoder.ReadHeader(Stream(0xff, 100, height: 7), 0));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			FujiCompressedDecoder.ReadHeader(Stream(0xff, 100, bits: 10), 0));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			FujiCompressedDecoder.ReadHeader(new byte[64], 0));
	}

	[TestMethod]
	public void Decode_LossyOrBayer_IsNotSupported()
	{
		var lossy = Stream(0xff, 100, lossless: 0);
		Assert.ThrowsExactly<NotSupportedException>(() => FujiCompressedDecoder.Decode(lossy, 0,
			lossy.Length, FujiCompressedDecoder.ReadHeader(lossy, 0), XTransPattern));
		var bayer = Stream(0xff, 100, type: 0);
		Assert.ThrowsExactly<NotSupportedException>(() => FujiCompressedDecoder.Decode(bayer, 0,
			bayer.Length, FujiCompressedDecoder.ReadHeader(bayer, 0), XTransPattern));
	}

	[TestMethod]
	public void Decode_AllOnesStream_FillsMosaicWithinRange()
	{
		// A 1 bit ends the unary part at once, so every sample is a fixed length code
		var data = Stream(0xff, 20000);
		var mosaic = FujiCompressedDecoder.Decode(data, 0, data.Length,
			FujiCompressedDecoder.ReadHeader(data, 0), XTransPattern);
		Assert.HasCount(24 * 6, mosaic);
		foreach ( var v in mosaic )
		{
			Assert.IsLessThanOrEqualTo(4095, v);
		}

		var again = FujiCompressedDecoder.Decode(data, 0, data.Length,
			FujiCompressedDecoder.ReadHeader(data, 0), XTransPattern);
		Assert.AreSequenceEqual(mosaic, again);
	}

	[TestMethod]
	public void Decode_AllZeroStream_IsRejectedAsInvalid()
	{
		var data = Stream(0x00, 2000);
		Assert.ThrowsExactly<InvalidDataException>(() => FujiCompressedDecoder.Decode(data, 0,
			data.Length, FujiCompressedDecoder.ReadHeader(data, 0), XTransPattern));
	}

	[TestMethod]
	public void Decode_BlockTableBeyondData_Throws()
	{
		var data = Stream(0xff, 100);
		Array.Resize(ref data, 40);
		Assert.ThrowsExactly<InvalidDataException>(() => FujiCompressedDecoder.Decode(data, 0,
			data.Length, FujiCompressedDecoder.ReadHeader(data, 0), XTransPattern));
	}

	[TestMethod]
	public void Raf_CompressedXTrans_GoesThroughTheFujiDecoder()
	{
		var stream = Stream(0xff, 20000);
		var file = SyntheticRaf.Create(24, 6, 12, stream, "X-H2S", XTransPattern);
		var raw = RawDecoder.Decode(file);
		Assert.AreEqual(24, raw.Width);
		Assert.AreEqual(6, raw.Height);
		Assert.HasCount(36, raw.CfaPattern);
	}

	[TestMethod]
	public void Raf_CompressedSizeMismatch_Throws()
	{
		var stream = Stream(0xff, 20000);
		var file = SyntheticRaf.Create(48, 6, 12, stream, "X-H2S", XTransPattern);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(file));
	}

	private static byte[] FujiStream(int dataLength, byte[]? data = null)
	{
		var header = new byte[32 + dataLength];
		header[0] = 0x49;
		header[1] = 0x53;
		header[2] = 1;
		header[3] = 16;
		header[4] = 12;
		header[6] = 6;
		header[7] = 3;
		header[10] = 24;
		header[11] = 3;
		header[13] = 1;
		header[15] = 1;
		header[19] = ( byte ) dataLength;
		data?.CopyTo(header, 32);
		return header;
	}

	private static readonly byte[] XTrans =
	[
		1, 0, 2, 1, 2, 0, 2, 1, 1, 0, 1, 1, 0, 1, 1, 2, 1, 1,
		1, 2, 0, 1, 0, 2, 0, 1, 1, 2, 1, 1, 2, 1, 1, 0, 1, 1
	];

	private static void DecodeFuji(byte[] stream) =>
		FujiCompressedDecoder.Decode(stream, 0, stream.Length,
			FujiCompressedDecoder.ReadHeader(stream, 0), XTrans);

	[TestMethod]
	public void Fuji_Signature_NeedsEnoughData()
	{
		Assert.IsFalse(FujiCompressedDecoder.HasSignature(new byte[8], 0));
		Assert.IsFalse(FujiCompressedDecoder.HasSignature(new byte[32], -1));
	}

	[TestMethod]
	public void Fuji_BlockTableOutsideTheFile_Throws()
	{
		var stream = FujiStream(0);
		Array.Resize(ref stream, 18);
		Assert.ThrowsExactly<InvalidDataException>(() => DecodeFuji(stream));
	}

	[TestMethod]
	public void Fuji_DataThatEndsEarly_Throws()
	{
		var stream = FujiStream(6, [0xff, 0xff, 0xff, 0xff, 0xff, 0xff]);
		Assert.ThrowsExactly<InvalidDataException>(() => DecodeFuji(stream));
	}

	[TestMethod]
	public void Fuji_RawCodeBeyondTheRange_Throws()
	{
		// forty zero bits take the escape route, then twelve ones make the largest raw code
		var stream = FujiStream(7, [0, 0, 0, 0, 0, 0xff, 0xf8]);
		Assert.ThrowsExactly<InvalidDataException>(() => DecodeFuji(stream));
	}

	[TestMethod]
	[DataRow(10, 10, 0)]
	[DataRow(10, 6, 1)]
	[DataRow(1 << 20, 1, 15)]
	public void Fuji_BitDiff(int value1, int value2, int expected) =>
		Assert.AreEqual(expected, FujiCompressedDecoder.BitDiff(value1, value2));
}
