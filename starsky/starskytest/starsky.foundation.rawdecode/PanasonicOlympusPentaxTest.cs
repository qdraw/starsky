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
		file[0] = (byte) 'I';
		file[1] = (byte) 'I';
		BitConverter.GetBytes(magic).CopyTo(file, 2);
		BitConverter.GetBytes(8u).CopyTo(file, 4);
		BitConverter.GetBytes((ushort) entries.Count).CopyTo(file, 8);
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

	[TestMethod]
	public void Orf_Detection_AcceptsBothVersionsAndRejectsTiff()
	{
		var orf = new byte[32];
		orf[0] = (byte) 'I';
		orf[1] = (byte) 'I';
		orf[2] = (byte) 'R';
		orf[3] = (byte) 'O';
		Assert.IsTrue(OrfDecoder.IsOrf(orf));
		orf[3] = (byte) 'S';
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
}
