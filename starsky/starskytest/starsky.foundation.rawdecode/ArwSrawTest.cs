using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Sony "Lossless compression S": tiles of YCbCr in a lossless JPEG, chroma at half width</summary>
[TestClass]
public sealed class ArwSrawTest
{
	private const int Centre = 16384;
	private const int Initial = 1 << 14;

	private static byte[] Jpeg(int[][] units)
	{
		using var ms = new MemoryStream();
		ms.Write([0xFF, 0xD8, 0xFF, 0xC4, 0, 2 + 1 + 16 + 15, 0]);
		var counts = new byte[16];
		counts[3] = 15;
		ms.Write(counts);
		for ( byte v = 0; v < 15; v++ )
		{
			ms.WriteByte(v);
		}

		// the frame width counts luma pixels, two per unit
		var width = units.Length * 2;
		ms.Write([0xFF, 0xC3, 0, 17, 15, 0, 1, (byte) ( width >> 8 ), (byte) width, 3, 1, 0x21, 0, 2,
			0x11, 0, 3, 0x11, 0]);
		ms.Write([0xFF, 0xDA, 0, 12, 3, 1, 0, 2, 0, 3, 0, 1, 0, 0]);

		var bits = new List<bool>();
		var previous = new[] { Initial, Initial, Initial, Initial };
		var previousLuma = Initial;
		foreach ( var unit in units )
		{
			for ( var c = 0; c < 4; c++ )
			{
				var prediction = c < 2 ? previousLuma : previous[c];
				var diff = unit[c] - prediction;
				var category = 0;
				while ( ( 1 << category ) <= Math.Abs(diff) )
				{
					category++;
				}

				Put(bits, category, 4);
				if ( category > 0 )
				{
					Put(bits, diff < 0 ? diff + ( ( 1 << category ) - 1 ) : diff, category);
				}

				if ( c < 2 )
				{
					previousLuma = unit[c];
				}
				else
				{
					previous[c] = unit[c];
				}
			}
		}

		while ( bits.Count % 8 != 0 )
		{
			bits.Add(true);
		}

		for ( var i = 0; i < bits.Count; i += 8 )
		{
			var b = 0;
			for ( var k = 0; k < 8; k++ )
			{
				b = ( b << 1 ) | ( bits[i + k] ? 1 : 0 );
			}

			ms.WriteByte((byte) b);
			if ( b == 0xFF )
			{
				ms.WriteByte(0);
			}
		}

		ms.Write([0xFF, 0xD9]);
		return ms.ToArray();
	}

	private static void Put(List<bool> bits, int value, int length)
	{
		for ( var i = length - 1; i >= 0; i-- )
		{
			bits.Add(( ( value >> i ) & 1 ) == 1);
		}
	}

	private static byte[] SrawFile(byte[] tile, int width, uint photometric = 6)
	{
		var tiff = new SyntheticTiff();
		var offset = tiff.Append(tile);
		var raw = tiff.WriteIfd(
		[
			SyntheticNef.Long(256, (uint) width),
			SyntheticNef.Long(257, 1),
			SyntheticNef.Short(258, 15),
			SyntheticNef.Short(259, 7),
			SyntheticNef.Short(262, (ushort) photometric),
			SyntheticNef.Short(277, 3),
			SyntheticNef.Short(322, (ushort) width),
			SyntheticNef.Short(323, 1),
			SyntheticNef.Long(324, (uint) offset),
			SyntheticNef.Long(325, (uint) tile.Length)
		]);
		var ifd0 = tiff.WriteIfd(
		[
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, "ILCE-7M4"),
			SyntheticNef.Long(330, (uint) raw)
		]);
		return tiff.Finish(ifd0);
	}

	[TestMethod]
	public void Decode_SrawTile_ConvertsYcbcrToRgbAtFullWidth()
	{
		// grey chroma: red = green = blue = luma
		var units = new[]
		{
			new[] { 2000, 2100, Centre, Centre }, new[] { 3000, 3100, Centre, Centre }
		};
		var raw = RawDecoder.Decode(SrawFile(Jpeg(units), 4));

		Assert.AreEqual(4, raw.Width);
		Assert.AreEqual(1, raw.Height);
		Assert.IsTrue(raw.IsDemosaiced);
		Assert.AreEqual(4 * 3, raw.Mosaic.Length);
		var luma = new[] { 2000, 2100, 3000, 3100 };
		for ( var x = 0; x < 4; x++ )
		{
			Assert.AreEqual(luma[x], raw.Mosaic[x * 3]);
			Assert.AreEqual(luma[x], raw.Mosaic[( x * 3 ) + 1]);
			Assert.AreEqual(luma[x], raw.Mosaic[( x * 3 ) + 2]);
		}
	}

	[TestMethod]
	public void Decode_SrawTile_AddsChromaAndInterpolatesBetweenUnits()
	{
		var units = new[]
		{
			new[] { 2000, 2000, Centre + 100, Centre + 200 },
			new[] { 2000, 2000, Centre + 300, Centre + 400 }
		};
		var raw = RawDecoder.Decode(SrawFile(Jpeg(units), 4));

		// pixel 0 uses the chroma of unit 0: red = luma + cr, blue = luma + cb
		Assert.AreEqual(2200, raw.Mosaic[0]);
		Assert.AreEqual(2100, raw.Mosaic[2]);
		// pixel 1 sits between unit 0 and unit 1: the mean of the chroma
		Assert.AreEqual(2000 + 300, raw.Mosaic[3]);
		Assert.AreEqual(2000 + 200, raw.Mosaic[5]);
		// the last pixel has no next unit and keeps the chroma of its own
		Assert.AreEqual(2400, raw.Mosaic[9]);
	}

	[TestMethod]
	public void Decode_SrawLevels_FollowTheDngOfThisMode()
	{
		var raw = RawDecoder.Decode(SrawFile(Jpeg([[2000, 2000, Centre, Centre]]), 2));

		Assert.AreEqual(1024, raw.BlackLevel[0]);
		Assert.AreEqual(15360, raw.WhiteLevel);
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Decode_WithoutAnyColourImage_IsNotSupported()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(SrawFile(Jpeg([[2000, 2000, Centre, Centre]]), 2, 2)));
	}

	[TestMethod]
	public void Decode_TileCountMismatch_IsInvalid()
	{
		// 4 pixels wide image, one tile of 2 pixels: needs two tiles
		var tiff = new SyntheticTiff();
		var tile = Jpeg([[2000, 2000, Centre, Centre]]);
		var offset = tiff.Append(tile);
		var raw = tiff.WriteIfd(
		[
			SyntheticNef.Long(256, 4), SyntheticNef.Long(257, 1), SyntheticNef.Short(259, 7),
			SyntheticNef.Short(262, 6), SyntheticNef.Short(277, 3), SyntheticNef.Short(322, 2),
			SyntheticNef.Short(323, 1), SyntheticNef.Long(324, (uint) offset),
			SyntheticNef.Long(325, (uint) tile.Length)
		]);
		var ifd0 = tiff.WriteIfd([SyntheticNef.Ascii(271, "SONY"), SyntheticNef.Long(330, (uint) raw)]);

		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(tiff.Finish(ifd0)));
	}
}
