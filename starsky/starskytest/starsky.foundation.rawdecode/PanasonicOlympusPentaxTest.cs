using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Codecs;
using global::starsky.foundation.rawdecode.Decoders;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class PanasonicOlympusPentaxTest
{
	/// <summary>Little endian TIFF with the given SHORT/LONG entries (value inline)</summary>
	private static byte[] Tiff(ushort magic, List<(ushort tag, ushort type, uint value)> entries,
		byte[] payload, int payloadOffset)
	{
		var file = new byte[payloadOffset + payload.Length];
		file[0] = ( byte ) 'I';
		file[1] = ( byte ) 'I';
		BitConverter.GetBytes(magic).CopyTo(file, 2);
		BitConverter.GetBytes(8u).CopyTo(file, 4);
		BitConverter.GetBytes(( ushort ) entries.Count).CopyTo(file, 8);
		var p = 10;
		foreach ( var (tag, type, value) in entries )
		{
			BitConverter.GetBytes(tag).CopyTo(file, p);
			BitConverter.GetBytes(type).CopyTo(file, p + 2);
			BitConverter.GetBytes(1u).CopyTo(file, p + 4);
			BitConverter.GetBytes(value).CopyTo(file, p + 8);
			p += 12;
		}

		payload.CopyTo(file, payloadOffset);
		return file;
	}

	private static byte[] Rw2(int format, int bits, int width, int height, byte[] payload) =>
		Tiff(0x55,
		[
			(0x02, 4, (uint) width), (0x03, 4, (uint) height), (0x09, 3, 1), (0x0a, 3, (uint) bits),
			(0x1c, 3, 10), (0x1d, 3, 10), (0x1e, 3, 10), (0x2d, 3, (uint) format),
			(0x118, 4, 1024)
		], payload, 1024);

	[TestMethod]
	public void Rw2_Blocks12Bit_ZeroBlocksGiveZeroPixels()
	{
		// 28 columns = two blocks of 14 pixels per row, 16 bytes each
		var file = Rw2(6, 12, 28, 16, new byte[16 * 2 * 16]);
		Assert.IsTrue(Rw2Decoder.IsRw2(file));
		var raw = RawDecoder.Decode(file);
		Assert.AreEqual(28, raw.Width);
		Assert.AreEqual(16, raw.Height);
		Assert.IsTrue(Array.TrueForAll(raw.Mosaic, v => v == 0));
		Assert.AreEqual(10, raw.BlackLevel[0]);
	}

	[TestMethod]
	public void Rw2_UnsupportedRawFormat_Throws()
	{
		var file = Rw2(8, 14, 28, 16, new byte[1024]);
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(file));
	}

	[TestMethod]
	public void Rw2_TruncatedBlocks_Throws()
	{
		var file = Rw2(6, 12, 28, 16, new byte[64]);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(file));
	}

	private static byte[] Rw2With(int format, int bits, int width, int height, int payloadBytes,
		params (ushort tag, ushort type, uint value)[] extra) =>
		Rw2Payload(format, bits, width, height, new byte[payloadBytes], extra);

	private static byte[] Noise(int length, uint seed)
	{
		var bytes = new byte[length];
		for ( var i = 0; i < bytes.Length; i++ )
		{
			seed = ( seed * 1664525 ) + 1013904223;
			bytes[i] = ( byte ) ( seed >> 24 );
		}

		return bytes;
	}

	private static byte[] Rw2Payload(int format, int bits, int width, int height, byte[] payload,
		params (ushort tag, ushort type, uint value)[] extra)
	{
		var entries = new List<(ushort tag, ushort type, uint value)>
		{
			(0x02, 4, (uint) width), (0x03, 4, (uint) height), (0x09, 3, 1), (0x0a, 3, (uint) bits),
			(0x1c, 3, 10), (0x1d, 3, 10), (0x1e, 3, 10), (0x2d, 3, (uint) format), (0x118, 4, 1024)
		};
		foreach ( var e in extra )
		{
			entries.RemoveAll(x => x.tag == e.tag);
			entries.Add(e);
		}

		entries.Sort((a, b) => a.tag.CompareTo(b.tag));
		return Tiff(0x55, entries, payload, 1024);
	}

	[TestMethod]
	public void Rw2_FourteenBitBlocks_HoldElevenPixels()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 14, 22, 16, 16 * 2 * 16));
		Assert.AreEqual(22, raw.Width);
		Assert.AreEqual(16383, raw.WhiteLevel);
	}

	[TestMethod]
	public void Rw2_ActiveBorders_CropTheMaskedPixels()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 20, 16 * 2 * 20,
			(0x04, 3, 2), (0x05, 3, 2), (0x06, 3, 18), (0x07, 3, 18)));
		Assert.AreEqual(16, raw.Width);
		Assert.AreEqual(16, raw.Height);
	}

	[TestMethod]
	[DataRow(1, new byte[] { 0, 1, 1, 2 })]
	[DataRow(2, new byte[] { 1, 0, 2, 1 })]
	[DataRow(3, new byte[] { 1, 2, 0, 1 })]
	[DataRow(4, new byte[] { 2, 1, 1, 0 })]
	public void Rw2_CfaTag_SelectsThePattern(int tag, byte[] expected)
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16, (0x09, 3, ( uint ) tag)));
		Assert.AreSequenceEqual(expected, raw.CfaPattern);
	}

	[TestMethod]
	public void Rw2_WhiteBalanceAndLimits_AreRead()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16,
			(0x24, 3, 2000), (0x25, 3, 1000), (0x26, 3, 1500),
			(0x0e, 3, 3000), (0x0f, 3, 3000), (0x10, 3, 3000)));
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(3000, raw.WhiteLevel);
	}

	[TestMethod]
	public void Rw2_FormatFour_AddsTheBlackOffset()
	{
		var raw = RawDecoder.Decode(Rw2With(4, 12, 28, 16, 0x10000));
		Assert.AreEqual(28, raw.Width);
		Assert.AreEqual(25, raw.BlackLevel[0]);
	}

	[TestMethod]
	[DataRow(2)]
	[DataRow(3)]
	public void Rw2_OlderLegacyFormats_KeepTheStoredBlack(int format)
	{
		// LibRaw only adds 15 when the encoding is 4
		var raw = RawDecoder.Decode(Rw2With(format, 12, 28, 16, 0x10000));
		Assert.AreEqual(10, raw.BlackLevel[0]);
	}

	[TestMethod]
	public void Rw2_LegacyStreamEndingBeforeTheLastPage_DoesNotThrowArgumentException()
	{
		// A short stream decodes what is there (like LibRaw) instead of failing with ArgumentException
		var raw = RawDecoder.Decode(Rw2With(3, 12, 400, 100, 1000));
		Assert.AreEqual(400, raw.Width);
		Assert.AreEqual(100, raw.Height);
	}

	[TestMethod]
	public void Rw2_RawDataOutsideTheFile_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Rw2With(6, 12, 28, 16, 64, (0x118, 4, 90000))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Rw2With(6, 12, 8, 8, 64)));
	}

	[TestMethod]
	[DataRow(6, 12, 28)]
	[DataRow(6, 14, 22)]
	[DataRow(3, 12, 28)]
	[DataRow(4, 14, 28)]
	public void Rw2_NoisyData_ExercisesEveryPredictorBranch(int format, int bits, int width)
	{
		var payload = Noise(Math.Max(0x20000, width * 16), 7);
		var raw = RawDecoder.Decode(Rw2Payload(format, bits, width, 16, payload));
		Assert.AreEqual(width, raw.Width);
		Assert.HasCount(width * 16, raw.Mosaic);
	}

	[TestMethod]
	public void Rw2_RowThatIsNotWholeBlocks_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Rw2With(6, 12, 27, 16, 16 * 2 * 16)));
	}

	[TestMethod]
	public void Rw2_NotRw2_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => Rw2Decoder.Decode(new byte[32]));
	}

	[TestMethod]
	public void Rw2_StripOffsetTag_IsUsedWhenThereIsNoRawOffset()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16,
			(0x118, 4, 0), (0x111, 4, 1024)));
		Assert.AreEqual(28, raw.Width);
	}

	[TestMethod]
	public void Rw2_StripLengthBeyondTheFile_UsesTheRest()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16, (0x117, 4, 9999999)));
		Assert.AreEqual(28, raw.Width);
	}

	[TestMethod]
	public void Rw2_TooSmallBorders_KeepTheWholeImage()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16,
			(0x04, 3, 2), (0x05, 3, 2), (0x06, 3, 3), (0x07, 3, 3)));
		Assert.AreEqual(28, raw.Width);
	}

	[TestMethod]
	public void Rw2_UnknownCfa_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16, (0x09, 3, 7))));
	}

	[TestMethod]
	[DataRow(14, 16383, 16319)]
	[DataRow(12, 4095, 4079)]
	public void Rw2_NominalLimit_IsLoweredToTheLinearRange(int bits, int limit, int expected)
	{
		var raw = RawDecoder.Decode(Rw2With(6, bits, bits == 14 ? 22 : 28, 16, 16 * 2 * 16,
			(0x0e, 3, ( uint ) limit), (0x0f, 3, ( uint ) limit), (0x10, 3, ( uint ) limit)));
		Assert.AreEqual(expected, raw.WhiteLevel);
	}

	[TestMethod]
	public void Rw2_OlderBodiesStoreBalanceRelativeToGreen()
	{
		var raw = RawDecoder.Decode(Rw2With(6, 12, 28, 16, 16 * 2 * 16, (0x11, 3, 512), (0x12, 3, 256)));
		Assert.AreSequenceEqual(new[] { 0.5, 1, 1 }, raw.AsShotNeutral!);
	}


	[TestMethod]
	public void Orf_Detection_AcceptsBothVersionsAndRejectsTiff()
	{
		var orf = new byte[32];
		orf[0] = ( byte ) 'I';
		orf[1] = ( byte ) 'I';
		orf[2] = ( byte ) 'R';
		orf[3] = ( byte ) 'O';
		Assert.IsTrue(OrfDecoder.IsOrf(orf));
		orf[3] = ( byte ) 'S';
		Assert.IsTrue(OrfDecoder.IsOrf(orf));
		Assert.IsFalse(OrfDecoder.IsOrf(Rw2(6, 12, 28, 16, new byte[16])));
	}

	[TestMethod]
	public void OlympusCompressed_MissingHeader_Throws()
	{
		var parameters = new OlympusCompressedDecoder.Parameters { T653 = 5, T652 = 12, T651 = 15 };
		Assert.ThrowsExactly<InvalidDataException>(() =>
			OlympusCompressedDecoder.Decode(new byte[64], 0, 64, 4, 4, parameters));
	}

	[TestMethod]
	public void Pef_NonPentaxTiff_IsNotDetected()
	{
		Assert.IsFalse(PefDecoder.IsPef(Rw2(6, 12, 28, 16, new byte[16])));
		Assert.IsFalse(PefDecoder.IsPef(new byte[4]));
	}

	[TestMethod]
	public void CameraProfiles_Key_NormalisesBrandNoise()
	{
		Assert.AreEqual("olympus|e520", CameraProfiles.Key("OLYMPUS IMAGING CORP.", "E-520"));
		Assert.AreEqual("olympus|e1", CameraProfiles.Key("OLYMPUS CORPORATION", "E-1"));
		Assert.AreEqual("panasonic|dmcgf1", CameraProfiles.Key("Panasonic", "DMC-GF1"));
		Assert.IsNotNull(CameraProfiles.Find("OLYMPUS IMAGING CORP.", "E-PM1"));
	}

	[TestMethod]
	public void Rw2_WithoutAnyRawOffset_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Rw2With(6, 12, 28, 16, 64, (0x118, 4, 0))));
	}
}
