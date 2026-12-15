using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Decoders;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Canon CR2 decoder: the ColorData layouts</summary>
[TestClass]
public sealed class Cr2DecoderTest
{
	private static byte[] ShortBytes(ushort[] values)
	{
		var bytes = new byte[values.Length * 2];
		Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
		return bytes;
	}

	private static byte[] Cr2(List<Entry> maker)
	{
		var samples = new ushort[32 * 16];
		Array.Fill(samples, ( ushort ) 1000);
		var tiff = new SyntheticTiff();
		tiff.Append([( byte ) 'C', ( byte ) 'R', 2, 0, 0, 0, 0, 0]);
		var jpeg = SonyCanonSyntheticTest.LosslessJpeg(samples, 16, 16, 2, 12);
		var stripOffset = tiff.Append(jpeg);
		// the raw IFD is recognised by looking for a frame header within 600 bytes
		tiff.Append(new byte[700]);
		var makerOffset = tiff.WriteIfd(maker);
		var exif = tiff.WriteIfd(
		[
			SyntheticTiff.Pointer(37500, 7, ( uint ) SyntheticTiff.IfdLength(maker), makerOffset)
		]);
		return tiff.Finish(tiff.WriteIfd(
		[
			SyntheticNef.Short(274, 1),
			SyntheticNef.Long(273, ( uint ) stripOffset),
			SyntheticNef.Long(279, ( uint ) jpeg.Length),
			SyntheticNef.Ascii(271, "Canon"),
			SyntheticNef.Ascii(272, "Canon EOS UNKNOWN"),
			SyntheticTiff.Pointer(34665, 4, 1, exif)
		]));
	}

	[TestMethod]
	[DataRow(582)]
	[DataRow(653)]
	[DataRow(674)]
	[DataRow(692)]
	[DataRow(702)]
	[DataRow(796)]
	[DataRow(1227)]
	[DataRow(1250)]
	[DataRow(1251)]
	[DataRow(1273)]
	[DataRow(1275)]
	[DataRow(1312)]
	[DataRow(1313)]
	[DataRow(1316)]
	[DataRow(1337)]
	[DataRow(1338)]
	[DataRow(1346)]
	[DataRow(1353)]
	[DataRow(1506)]
	[DataRow(1560)]
	[DataRow(1592)]
	[DataRow(1602)]
	public void Cr2_ColorDataOfEveryKnownCount_GivesTheAsShotNeutral(int count)
	{
		var colour = new ushort[count];
		Array.Fill(colour, ( ushort ) 1000);
		var raw = Cr2Decoder.Decode(Cr2([new Entry(0x4001, 3, ( uint ) count, ShortBytes(colour))]));
		Assert.IsNotNull(raw.AsShotNeutral, count.ToString());
	}

	[TestMethod]
	public void Cr2_ColorDataStoredAsBytes_IsRead()
	{
		var words = new ushort[2560];
		Array.Fill(words, ( ushort ) 1000);
		var raw = Cr2Decoder.Decode(Cr2([SyntheticNef.Undefined(0x4001, ShortBytes(words))]));
		Assert.IsNotNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Cr2_ColorDataWithAnUnknownCount_GivesNoNeutral()
	{
		var raw = Cr2Decoder.Decode(Cr2([new Entry(0x4001, 3, 100, ShortBytes(new ushort[100]))]));
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Cr2_ColorDataWithCountsBesideTheKnownOnes_GivesNoNeutral()
	{
		int[] known =
		[
			582, 653, 674, 692, 702, 796, 1227, 1250, 1251, 1273, 1275, 1312, 1313, 1316, 1337, 1338,
			1346, 1353, 1506, 1560, 1592, 1602, 5120
		];
		// the compiler turns the switch into a search tree: a count must reach every leaf without matching it
		var unknown = known.SelectMany(k => new[] { k - 1, k + 1 }).Except(known)
			.Concat([0, 1, 100, 600, 1000, 1500, 1700, 3000, 6000]).Distinct();
		foreach ( var count in unknown )
		{
			var raw = Cr2Decoder.Decode(Cr2([new Entry(0x4001, 3, ( uint ) count, ShortBytes(new ushort[count]))]));
			Assert.IsNull(raw.AsShotNeutral, count.ToString());
		}
	}
}
