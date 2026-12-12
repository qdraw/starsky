using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Linear (3 plane), floating point and lossy JPEG DNG</summary>
[TestClass]
public sealed class DngVariantsTest
{
	private static readonly int[] Pixel = [6000, 11000, 11000];
	private static readonly byte[] RggbPattern = [0, 1, 1, 2];
	private static readonly float[] HalfFloats = [0.5f, 0.5f, 0.5f, 0.5f];
	#region file builders

	internal static Entry Longs(ushort tag, params uint[] values)
	{
		var bytes = values.SelectMany(BitConverter.GetBytes).ToArray();
		return new Entry(tag, 4, ( uint ) values.Length, bytes);
	}

	/// <summary>Written as rationals, which is how DNG stores non-integer values</summary>
	internal static Entry Doubles(ushort tag, params double[] values)
	{
		var bytes = values.SelectMany(v => BitConverter.GetBytes(( uint ) Math.Round(v * 1_000_000))
			.Concat(BitConverter.GetBytes(1_000_000u))).ToArray();
		return new Entry(tag, 5, ( uint ) values.Length, bytes);
	}

	internal sealed record Layout(
		int Width,
		int Height,
		int Samples = 1,
		int Bits = 16,
		ushort Compression = 1,
		uint Photometric = 34892,
		int Tile = 0,
		uint Predictor = 1,
		ushort Format = 1,
		List<Entry>? Extra = null);

	internal static byte[] Dng(Layout l, params byte[][] blocks)
	{
		var tiff = new SyntheticTiff();
		var offsets = blocks.Select(b => ( uint ) tiff.Append(b)).ToArray();
		var counts = blocks.Select(b => ( uint ) b.Length).ToArray();
		var entries = new List<Entry>
		{
			SyntheticNef.Long(256, (uint) l.Width),
			SyntheticNef.Long(257, (uint) l.Height),
			SyntheticNef.Short(258, Enumerable.Repeat((ushort) l.Bits, l.Samples).ToArray()),
			SyntheticNef.Short(259, l.Compression),
			SyntheticNef.Short(262, (ushort) l.Photometric),
			SyntheticNef.Short(277, (ushort) l.Samples),
			SyntheticNef.Ascii(271, "TEST"),
			SyntheticNef.Ascii(272, "Variant"),
			SyntheticNef.Undefined(50706, [1, 4, 0, 0])
		};
		if ( l.Tile > 0 )
		{
			entries.Add(SyntheticNef.Long(322, ( uint ) l.Tile));
			entries.Add(SyntheticNef.Long(323, ( uint ) l.Tile));
			entries.Add(Longs(324, offsets));
			entries.Add(Longs(325, counts));
		}
		else
		{
			entries.Add(SyntheticNef.Long(278, ( uint ) l.Height));
			entries.Add(Longs(273, offsets));
			entries.Add(Longs(279, counts));
		}

		if ( l.Predictor != 1 )
		{
			entries.Add(SyntheticNef.Short(317, ( ushort ) l.Predictor));
		}

		if ( l.Format != 1 )
		{
			entries.Add(SyntheticNef.Short(339, l.Format));
		}

		if ( l.Extra != null )
		{
			entries.AddRange(l.Extra);
		}

		return tiff.Finish(tiff.WriteIfd(entries));
	}

	internal static byte[] Words(IEnumerable<int> values) =>
		values.SelectMany(v => BitConverter.GetBytes(( ushort ) v)).ToArray();

	private static byte[] Deflate(byte[] data)
	{
		using var output = new MemoryStream();
		using ( var zlib = new ZLibStream(output, CompressionLevel.Optimal, true) )
		{
			zlib.Write(data);
		}

		return output.ToArray();
	}

	private static int[] Ramp(int count, int start = 100, int step = 37) =>
		Enumerable.Range(0, count).Select(i => ( start + ( i * step ) ) % 60000).ToArray();

	#endregion

	#region linear

	[TestMethod]
	public void Linear_ThreePlanes_AreKeptInterleaved()
	{
		var values = Ramp(4 * 3 * 3);
		var file = Dng(new Layout(4, 3, 3), Words(values));
		var raw = RawDecoder.Decode(file);
		Assert.IsTrue(raw.IsDemosaiced);
		Assert.AreEqual(4, raw.Width);
		Assert.AreEqual(3, raw.Height);
		Assert.AreSequenceEqual(values.Select(v => ( ushort ) v).ToArray(), raw.Mosaic);
		Assert.AreEqual(65535, raw.WhiteLevel);
	}

	[TestMethod]
	public void Linear_Tiles_PredictorAndDeflate_AreUndone()
	{
		// 5x5 in tiles of 4 gives four tiles, three of them partial
		const int width = 5;
		const int height = 5;
		var image = Ramp(width * height * 3, 500, 11);
		var blocks = new List<byte[]>();
		foreach ( var ty in new[] { 0, 4 } )
		{
			foreach ( var tx in new[] { 0, 4 } )
			{
				var tile = new int[4 * 4 * 3];
				for ( var y = 0; y < 4 && ty + y < height; y++ )
				{
					for ( var x = 0; x < 4 && tx + x < width; x++ )
					{
						for ( var c = 0; c < 3; c++ )
						{
							tile[( ( ( y * 4 ) + x ) * 3 ) + c] = image[( ( ( ( ty + y ) * width ) + tx + x ) * 3 ) + c];
						}
					}
				}

				// horizontal differencing with the three samples of a pixel as neighbours
				var coded = new int[tile.Length];
				for ( var i = 0; i < tile.Length; i++ )
				{
					var x = i % 12;
					coded[i] = x < 3 ? tile[i] : tile[i] - tile[i - 3];
				}

				blocks.Add(Deflate(Words(coded)));
			}
		}

		var file = Dng(new Layout(width, height, 3, Compression: 8, Tile: 4, Predictor: 2),
			blocks.ToArray());
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(image.Select(v => ( ushort ) v).ToArray(), raw.Mosaic);
	}

	[TestMethod]
	public void Linear_Mono_IsSpreadOverThePlanes()
	{
		var values = Ramp(6);
		var raw = RawDecoder.Decode(Dng(new Layout(3, 2), Words(values)));
		Assert.IsTrue(raw.IsDemosaiced);
		Assert.HasCount(18, raw.Mosaic);
		Assert.AreEqual(values[4], raw.Mosaic[12]);
		Assert.AreEqual(values[4], raw.Mosaic[13]);
		Assert.AreEqual(values[4], raw.Mosaic[14]);
	}

	[TestMethod]
	public void Linear_BlackLevel_IsAveragedPerPlane()
	{
		var extra = new List<Entry>
		{
			// two by two repeat, three planes: row, column, plane
			Longs(50713, 2, 2),
			Doubles(50714, 10, 20, 30, 10, 20, 30, 12, 20, 30, 12, 20, 30)
		};
		var raw = RawDecoder.Decode(Dng(new Layout(2, 2, 3, Extra: extra), Words(Ramp(12))));
		Assert.AreSequenceEqual(new[] { 11.0, 20, 30 }, raw.BlackLevel);

		var single = new List<Entry> { Doubles(50714, 5) };
		var mono = RawDecoder.Decode(Dng(new Layout(2, 2, Extra: single), Words(Ramp(4))));
		Assert.AreSequenceEqual(new[] { 5.0, 5, 5 }, mono.BlackLevel);
	}

	[TestMethod]
	public void Linear_ActiveArea_CropsThePixels()
	{
		var values = Ramp(4 * 4 * 3);
		var extra = new List<Entry> { Longs(50829, 1, 1, 3, 4) };
		var raw = RawDecoder.Decode(Dng(new Layout(4, 4, 3, Extra: extra), Words(values)));
		Assert.AreEqual(3, raw.Width);
		Assert.AreEqual(2, raw.Height);
		Assert.AreEqual(values[( ( 1 * 4 ) + 1 ) * 3], raw.Mosaic[0]);
		Assert.AreEqual(values[( ( 2 * 4 ) + 3 ) * 3 + 2], raw.Mosaic[^1]);

		// an area that is the whole image, or lies outside of it, changes nothing
		foreach ( var area in new[] { new uint[] { 0, 0, 4, 4 }, [0, 0, 9, 9], [2, 2, 2, 4] } )
		{
			var same = RawDecoder.Decode(Dng(new Layout(4, 4, 3,
				Extra: [Longs(50829, area)]), Words(values)));
			Assert.AreEqual(4, same.Width);
		}
	}

	[TestMethod]
	public void Linear_LinearizationTable_MapsEveryPlane()
	{
		var table = Enumerable.Range(0, 16).Select(i => ( ushort ) ( i * 100 )).ToArray();
		var extra = new List<Entry> { SyntheticNef.Short(50712, table) };
		var raw = RawDecoder.Decode(Dng(new Layout(2, 1, 3, 16, Extra: extra), Words([1, 2, 3, 4, 5, 99])));
		Assert.AreSequenceEqual(new ushort[] { 100, 200, 300, 400, 500, 1500 }, raw.Mosaic);
	}

	[TestMethod]
	public void Linear_FourSamples_AreNotAColourImage()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Dng(new Layout(2, 1, 4), Words(Ramp(8)))));
	}

	[TestMethod]
	public void Linear_FiveSamples_AreRejected()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Dng(new Layout(2, 1, 5), Words(Ramp(10)))));
	}

	[TestMethod]
	public void Linear_Render_UsesTheValuesWithoutDemosaic()
	{
		// a flat grey image stays grey
		var values = Enumerable.Repeat(20000, 16 * 16 * 3).ToArray();
		var raw = RawDecoder.Decode(Dng(new Layout(16, 16, 3), Words(values)));
		var image = global::starsky.foundation.rawdecode.Processing.RawRenderer.Render(raw);
		Assert.AreEqual(image.Pixels[0], image.Pixels[1]);
		Assert.AreEqual(image.Pixels[1], image.Pixels[2]);
		Assert.AreEqual(image.Pixels[0], image.Pixels[^1]);
	}

	[TestMethod]
	public void Linear_Render_AppliesBlackAndWhiteBalancePerPlane()
	{
		var extra = new List<Entry>
		{
			Doubles(50714, 1000, 1000, 1000), Doubles(50717, 21000, 21000, 21000),
			Doubles(50728, 0.5, 1, 1)
		};
		var values = Enumerable.Range(0, 16 * 16).SelectMany(_ => Pixel).ToArray();
		var raw = RawDecoder.Decode(Dng(new Layout(16, 16, 3, Extra: extra), Words(values)));
		var image = global::starsky.foundation.rawdecode.Processing.RawRenderer.Render(raw, true, false);
		// the red plane is half as sensitive, so the balance makes red and green equal
		Assert.AreEqual(image.Pixels[0], image.Pixels[1]);
	}

	#endregion

	#region floating point

	private static byte[] EncodeFloatRow(float[] values, int bytesPerSample, int stride)
	{
		var n = values.Length;
		var row = new byte[n * bytesPerSample];
		for ( var j = 0; j < n; j++ )
		{
			var be = bytesPerSample switch
			{
				2 => BitConverter.GetBytes(BitConverter.HalfToUInt16Bits(( Half ) values[j]))
					.Reverse().ToArray(),
				3 => Fp24(values[j]),
				_ => BitConverter.GetBytes(values[j]).Reverse().ToArray()
			};
			for ( var k = 0; k < bytesPerSample; k++ )
			{
				row[( k * n ) + j] = be[k];
			}
		}

		for ( var i = row.Length - 1; i >= stride; i-- )
		{
			row[i] -= row[i - stride];
		}

		return row;
	}

	private static byte[] Fp24(float value)
	{
		var bits = BitConverter.SingleToUInt32Bits(value);
		var sign = bits >> 31;
		if ( ( bits & 0x7fffffff ) == 0 )
		{
			return [( byte ) ( sign << 7 ), 0, 0];
		}

		var exponent = ( int ) ( ( bits >> 23 ) & 0xff ) - 127 + 63;
		var mantissa = ( bits >> 7 ) & 0xffff;
		return [( byte ) ( ( sign << 7 ) | ( uint ) exponent ), ( byte ) ( mantissa >> 8 ), ( byte ) mantissa];
	}

	private static byte[] FloatBlock(float[] image, int width, int rows, int samples,
		int bytesPerSample, int stride)
	{
		var bytes = new List<byte>();
		for ( var y = 0; y < rows; y++ )
		{
			bytes.AddRange(EncodeFloatRow(image.AsSpan(y * width * samples, width * samples).ToArray(),
				bytesPerSample, stride));
		}

		return Deflate(bytes.ToArray());
	}

	private static List<Entry> CfaTags(double white = 4000) =>
	[
		Longs(33421, 2, 2), SyntheticNef.Undefined(33422, RggbPattern), Doubles(50717, white)
	];

	[TestMethod]
	[DataRow(16, 3, 1, 1, 8)]
	[DataRow(24, 34894, 2, 1, 8)]
	[DataRow(32, 34895, 4, 1, 8)]
	[DataRow(16, 3, 1, 3, 8)]
	// 32946 is the pre-standard TIFF id for the same deflate stream
	[DataRow(16, 3, 1, 1, 32946)]
	[DataRow(32, 34895, 4, 1, 32946)]
	public void Float_Deflated_RoundTrips(int bits, int predictor, int xFactor, int samples,
		int compression)
	{
		const int width = 8;
		const int height = 4;
		var image = Enumerable.Range(0, width * height * samples).Select(i => ( float ) ( 100 + ( i * 13 ) ))
			.ToArray();
		var block = FloatBlock(image, width, height, samples, bits / 8, samples * xFactor);
		var extra = samples == 1
			? CfaTags()
			: [Doubles(50717, 4000)];
		var file = Dng(new Layout(width, height, samples, bits, ( ushort ) compression, samples == 1 ? 32803u : 34892u,
			Predictor: ( uint ) predictor, Format: 3, Extra: extra), block);
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(image.Select(v => ( ushort ) v).ToArray(), raw.Mosaic);
		Assert.AreEqual(4000, raw.WhiteLevel);
	}

	[TestMethod]
	public void Float_Tiles_AreAssembled()
	{
		const int width = 6;
		const int height = 6;
		var image = Enumerable.Range(0, width * height).Select(i => ( float ) ( 200 + i )).ToArray();
		var blocks = new List<byte[]>();
		foreach ( var ty in new[] { 0, 4 } )
		{
			foreach ( var tx in new[] { 0, 4 } )
			{
				var tile = new float[16];
				for ( var y = 0; y < 4 && ty + y < height; y++ )
				{
					for ( var x = 0; x < 4 && tx + x < width; x++ )
					{
						tile[( y * 4 ) + x] = image[( ( ty + y ) * width ) + tx + x];
					}
				}

				blocks.Add(FloatBlock(tile, 4, 4, 1, 2, 1));
			}
		}

		var file = Dng(new Layout(width, height, 1, 16, 8, 32803, 4, 3, 3, CfaTags()),
			blocks.ToArray());
		Assert.AreSequenceEqual(image.Select(v => ( ushort ) v).ToArray(), RawDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	public void Float_Uncompressed_IsReadInFileOrder()
	{
		var image = new[] { 100f, 200.4f, 300.6f, 4000f, 5f, 6f, 7f, 8f };
		var bytes = image.SelectMany(BitConverter.GetBytes).ToArray();
		var file = Dng(new Layout(4, 2, 1, 32, 1, 32803, Format: 3, Extra: CfaTags(9000)), bytes);
		Assert.AreSequenceEqual(new ushort[] { 100, 200, 301, 4000, 5, 6, 7, 8 },
			RawDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	public void Float_NormalisedToOne_IsStretchedToSixteenBits()
	{
		var image = new[] { 0f, 0.5f, 1f, 2f, float.NaN, float.PositiveInfinity, 0.25f, 0.125f };
		var bytes = image.SelectMany(BitConverter.GetBytes).ToArray();
		var extra = CfaTags(1);
		extra.Add(Doubles(50714, 0.125, 0.125, 0.125, 0.125));
		extra.Add(Longs(50713, 2, 2));
		var raw = RawDecoder.Decode(Dng(new Layout(4, 2, 1, 32, 1, 32803, Format: 3, Extra: extra), bytes));
		Assert.AreSequenceEqual(new ushort[] { 0, 32768, 65535, 65535, 0, 0, 16384, 8192 }, raw.Mosaic);
		Assert.AreEqual(65535, raw.WhiteLevel);
		Assert.AreEqual(8191.875, raw.BlackLevel[0], 0.01);
	}

	[TestMethod]
	public void Float_WithoutWhiteLevel_UsesTheFullRange()
	{
		var bytes = HalfFloats.SelectMany(BitConverter.GetBytes).ToArray();
		var extra = new List<Entry> { Longs(33421, 2, 2), SyntheticNef.Undefined(33422, RggbPattern) };
		var raw = RawDecoder.Decode(Dng(new Layout(2, 2, 1, 32, 1, 32803, Format: 3, Extra: extra), bytes));
		Assert.AreEqual(65535, raw.WhiteLevel);
	}

	[TestMethod]
	public void Float_Subnormal_Infinite_AndNanHalfValues_AreHandled()
	{
		// half precision: 0x0001 (smallest subnormal), 0x7c00 (infinity), 0x7e00 (nan), 0x3c00 (one)
		var words = new ushort[] { 0x0001, 0x7c00, 0x7e00, 0x3c00 };
		var bytes = words.SelectMany(BitConverter.GetBytes).ToArray();
		var extra = CfaTags(1);
		var raw = RawDecoder.Decode(Dng(new Layout(2, 2, 1, 16, 1, 32803, Format: 3, Extra: extra), bytes));
		Assert.AreEqual(0, raw.Mosaic[0]);
		Assert.AreEqual(0, raw.Mosaic[1]);
		Assert.AreEqual(0, raw.Mosaic[2]);
		Assert.AreEqual(65535, raw.Mosaic[3]);
	}

	[TestMethod]
	public void Float_Fp24_EdgeValues_AreDecoded()
	{
		// zero, a normal value, the subnormal range, the maximum (exponent 127) and not a number
		byte[][] samples =
		[
			[0x00, 0x00, 0x00], [0x80, 0x00, 0x00], [0x40, 0x00, 0x00], [0x00, 0x80, 0x00],
			[0x7f, 0x00, 0x00], [0x7f, 0x12, 0x34], [0xbf, 0x00, 0x00], [0x00, 0x00, 0x01]
		];
		var row = new byte[24];
		for ( var k = 0; k < 3; k++ )
		{
			for ( var j = 0; j < 8; j++ )
			{
				row[( k * 8 ) + j] = samples[j][k];
			}
		}

		// the floating point predictor: byte wise differences over the row
		for ( var i = row.Length - 1; i >= 1; i-- )
		{
			row[i] -= row[i - 1];
		}

		var file = Dng(new Layout(8, 1, 1, 24, 8, 32803, Predictor: 3, Format: 3, Extra: CfaTags(1)),
			Deflate(row));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(new ushort[] { 0, 0, 65535, 0, 65535, 0, 0, 0 }, raw.Mosaic);
	}

	[TestMethod]
	public void Float_Errors_AreReported()
	{
		var block = FloatBlock(new float[16], 4, 4, 1, 2, 1);
		var cfa = CfaTags();
		// bit depth with no floating point form
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 12, 8, 32803, Predictor: 3, Format: 3, Extra: cfa), block)));
		// lossless JPEG cannot hold floating point
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 16, 7, 32803, Predictor: 3, Format: 3, Extra: cfa), block)));
		// a predictor that only exists for integers
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 16, 8, 32803, Predictor: 2, Format: 3, Extra: cfa), block)));
		// plain floats without a predictor are fine, deflated ones need it
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 16, 8, 32803, Predictor: 1, Format: 3, Extra: cfa), block)));
		// signed integers
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 16, 1, 32803, Format: 2, Extra: cfa), new byte[32])));
		// not enough rows
		var shortBlock = FloatBlock(new float[8], 4, 2, 1, 2, 1);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 16, 8, 32803, Predictor: 3, Format: 3, Extra: cfa), shortBlock)));
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(
			Dng(new Layout(4, 4, 1, 32, 1, 32803, Format: 3, Extra: cfa), new byte[8])));
	}

	#endregion

	[TestMethod]
	public void Linear_OneBlackLevelForThreePlanes_LeavesTheOthersAtZero()
	{
		var extra = new List<Entry> { Doubles(50714, 5) };
		var raw = RawDecoder.Decode(Dng(new Layout(2, 2, 3, Extra: extra), Words(Ramp(12))));
		Assert.AreSequenceEqual(new[] { 5.0, 0, 0 }, raw.BlackLevel);
	}

	[TestMethod]
	public void Float_Fp24_NegativeInfinity_IsTheLowestValue()
	{
		byte[][] samples = [[0xff, 0x00, 0x00], [0x7f, 0x00, 0x00]];
		var row = new byte[6];
		for ( var k = 0; k < 3; k++ )
		{
			for ( var j = 0; j < 2; j++ )
			{
				row[( k * 2 ) + j] = samples[j][k];
			}
		}

		for ( var i = row.Length - 1; i >= 1; i-- )
		{
			row[i] -= row[i - 1];
		}

		var file = Dng(new Layout(2, 1, 1, 24, 8, 32803, Predictor: 3, Format: 3, Extra: CfaTags(1)),
			Deflate(row));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(new ushort[] { 0, 65535 }, raw.Mosaic);
	}

	[TestMethod]
	public void Float_BigEndianFile_GivesTheSameValuesAsLittleEndian()
	{
		var image = new[] { 100f, 200.4f, 300.6f, 4000f, 5f, 6f, 7f, 8f };
		var little = image.SelectMany(System.BitConverter.GetBytes).ToArray();
		var big = image.SelectMany(v => System.BitConverter.GetBytes(v).Reverse()).ToArray();
		List<Entry> Entries()
		{
			var entries = DngBlocksTest.Common(4, 2, 32, 1);
			entries.RemoveAll(e => e.Tag == 50717);
			entries.Add(SyntheticNef.Short(339, 3));
			entries.Add(Doubles(50717, 9000));
			return entries;
		}

		var expected = global::starsky.foundation.rawdecode.Decoders.DngDecoder
			.Decode(DngBlocksTest.Build(Entries(), false, false, little)).Mosaic;
		var actual = global::starsky.foundation.rawdecode.Decoders.DngDecoder
			.Decode(DngBlocksTest.Build(Entries(), false, true, big)).Mosaic;
		Assert.AreSequenceEqual(expected, actual);
		Assert.AreEqual(301, actual[2]);
	}
}
