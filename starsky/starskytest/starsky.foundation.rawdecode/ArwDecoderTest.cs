using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Decoders;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Sony ARW decoder: sRAW tiles, crops and black level fallbacks</summary>
[TestClass]
public sealed class ArwDecoderTest
{
	private static byte[] SrawFile(byte[] tile, List<Entry> rawEntries, bool makeAndModel)
	{
		var tiff = new SyntheticTiff();
		var offset = tiff.Append(tile);
		var entries = rawEntries.Select(e => e).ToList();
		entries.Add(SyntheticNef.Long(324, ( uint ) offset));
		entries = entries.OrderBy(e => e.Tag).ToList();
		var raw = tiff.WriteIfd(entries);
		var ifd0 = new List<Entry>();
		if ( makeAndModel )
		{
			ifd0.Add(SyntheticNef.Ascii(271, "SONY"));
			ifd0.Add(SyntheticNef.Ascii(272, "ILCE-7M4"));
		}

		ifd0.Add(SyntheticNef.Long(330, ( uint ) raw));
		return tiff.Finish(tiff.WriteIfd(ifd0));
	}

	private static List<Entry> SrawEntries(int tile, ushort tileWidth = 4, ushort tileHeight = 1,
		uint? count = null, bool withCount = true)
	{
		var entries = new List<Entry>
		{
			SyntheticNef.Long(256, 4),
			SyntheticNef.Long(257, 1),
			SyntheticNef.Short(258, 15),
			SyntheticNef.Short(259, 7),
			SyntheticNef.Short(262, 6),
			SyntheticNef.Short(277, 3),
			SyntheticNef.Short(322, tileWidth),
			SyntheticNef.Short(323, tileHeight)
		};
		if ( withCount )
		{
			entries.Add(SyntheticNef.Long(325, count ?? ( uint ) tile));
		}

		return entries;
	}

	private static readonly int[] ExpectedCrop = [0, 0, 2, 1];

	private static byte[] SrawJpeg() => LosslessJpegDecoderTest.ZeroScanJpeg(4, [0x21, 0x11, 0x11], 15);

	[TestMethod]
	public void ArwSraw_WithoutMakeAndModelButWithCrop_UsesDefaultsAndKeepsTheCrop()
	{
		var tile = SrawJpeg();
		var entries = SrawEntries(tile.Length);
		entries.Add(SyntheticNef.Short(50719, 0, 0));
		entries.Add(SyntheticNef.Short(50720, 2, 1));

		var raw = ArwDecoder.Decode(SrawFile(tile, entries, false));

		Assert.AreEqual("SONY", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
		Assert.IsTrue(raw.IsDemosaiced);
		Assert.AreSequenceEqual(ExpectedCrop, raw.DefaultCrop!);
	}

	[TestMethod]
	public void ArwSraw_WithoutCrop_HasNoDefaultCrop()
	{
		var tile = SrawJpeg();
		var raw = ArwDecoder.Decode(SrawFile(tile, SrawEntries(tile.Length), true));
		Assert.IsNull(raw.DefaultCrop);
		Assert.AreEqual("ILCE-7M4", raw.Model);
	}

	[TestMethod]
	public void ArwSraw_ZeroTileWidth_IsInvalid()
	{
		var tile = SrawJpeg();
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(SrawFile(tile, SrawEntries(tile.Length, 0), true)));
	}

	[TestMethod]
	public void ArwSraw_ZeroTileHeight_IsInvalid()
	{
		var tile = SrawJpeg();
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(SrawFile(tile, SrawEntries(tile.Length, 4, 0), true)));
	}

	[TestMethod]
	public void ArwSraw_WithoutByteCounts_IsInvalid()
	{
		var tile = SrawJpeg();
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(SrawFile(tile, SrawEntries(tile.Length, withCount: false), true)));
	}

	[TestMethod]
	public void ArwSraw_OffsetAndCountListsOfDifferentLength_IsInvalid()
	{
		var tile = SrawJpeg();
		var entries = SrawEntries(tile.Length, withCount: false);
		entries.Add(SyntheticNef.Short(325, 1, 1));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(SrawFile(tile, entries, true)));
	}

	[TestMethod]
	public void ArwSraw_TileOutsideTheFile_IsInvalid()
	{
		var tile = SrawJpeg();
		var entries = SrawEntries(tile.Length, count: 0x7FFFFFF0);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(SrawFile(tile, entries, true)));
	}

	[TestMethod]
	[DataRow(new byte[] { 0x11, 0x11, 0x11 })]
	[DataRow(new byte[] { 0x11, 0x11, 0x11, 0x11 })]
	[DataRow(new byte[] { 0x22, 0x11, 0x11 })]
	public void ArwSraw_TileWithAnotherLayout_IsNotSupported(byte[] sampling)
	{
		var tile = LosslessJpegDecoderTest.ZeroScanJpeg(4, sampling, 15);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			ArwDecoder.Decode(SrawFile(tile, SrawEntries(tile.Length), true)));
	}

	private static byte[] Arw2File(int width, int height, ushort compression, int stripLength)
	{
		var tiff = new SyntheticTiff();
		var offset = tiff.Append(new byte[stripLength]);
		return tiff.Finish(tiff.WriteIfd(
		[
			SyntheticNef.Long(256, ( uint ) width),
			SyntheticNef.Long(257, ( uint ) height),
			SyntheticNef.Short(258, 14),
			SyntheticNef.Short(259, compression),
			SyntheticNef.Short(262, 32803),
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, "ILCE-7"),
			SyntheticNef.Long(273, ( uint ) offset),
			SyntheticNef.Long(278, ( uint ) height),
			SyntheticNef.Long(279, ( uint ) stripLength),
			SyntheticNef.Short(0x7010, 0, 4000, 8000, 12000, 16000, 16383, 16383, 16383, 16383)
		]));
	}

	[TestMethod]
	public void Arw_WideCompressedWithoutBlackLevel_FallsBackTo512()
	{
		var raw = ArwDecoder.Decode(Arw2File(3900, 2, 32767, 3900 * 2));
		Assert.AreSequenceEqual(new double[] { 512, 512, 512, 512 }, raw.BlackLevel);
	}

	[TestMethod]
	public void Arw_WideUncompressedWithoutBlackLevel_FallsBackToTheBitDepth()
	{
		var raw = ArwDecoder.Decode(Arw2File(3900, 2, 1, 3900 * 2 * 2));
		Assert.AreSequenceEqual(new double[] { 512, 512, 512, 512 }, raw.BlackLevel);
	}
}
