using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Decoders;
using global::starsky.foundation.rawdecode.Codecs;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Canon sRAW and mRAW: YCbCr in a subsampled lossless JPEG</summary>
[TestClass]
public sealed class Cr2SrawTest
{
	private static readonly int[] HorizontalRamp = [100, 200, 300, 400, 500, 500];
	private static readonly int[] VerticalRamp = [100, 200, 300, 300];
	private const int Precision = 15;
	private const int Centre = 16384;

	private sealed class Bits
	{
		private readonly List<byte> _bytes = [];
		private int _acc;
		private int _count;

		public void Write(int value, int length)
		{
			for ( var i = length - 1; i >= 0; i-- )
			{
				_acc = ( _acc << 1 ) | ( ( value >> i ) & 1 );
				if ( ++_count == 8 )
				{
					_bytes.Add((byte) _acc);
					if ( _acc == 0xFF )
					{
						_bytes.Add(0);
					}

					_acc = 0;
					_count = 0;
				}
			}
		}

		public void Align()
		{
			while ( _count != 0 )
			{
				Write(1, 1);
			}
		}

		public void Marker(int marker)
		{
			Align();
			_bytes.AddRange([0xFF, (byte) marker]);
		}

		public byte[] ToArray()
		{
			Align();
			return _bytes.ToArray();
		}
	}

	private sealed record Scan(
		int Units,
		int Rows,
		int Sraw,
		int FrameWidth,
		int FrameHeight,
		int Restart = 0,
		int Predictor = 1,
		int LumaSampling = -1,
		bool OmitChromaTable = false,
		int PointTransform = 0,
		bool OmitLumaTable = false);

	/// <summary>
	///     The unit order and predictions the camera uses: luma from the luma before it, chroma
	///     from the chroma of the unit before, the first unit of a row from the row above
	/// </summary>
	private static byte[] Jpeg(ushort[] samples, Scan s)
	{
		var clrs = 3 + s.Sraw;
		using var ms = new MemoryStream();
		ms.Write([0xFF, 0xD8]);
		var counts = new byte[16];
		counts[3] = 15;
		foreach ( var id in s.OmitChromaTable ? new byte[] { 0 } : s.OmitLumaTable ? [1] : [0, 1] )
		{
			ms.Write([0xFF, 0xC4, 0, 2 + 1 + 16 + 15, id]);
			ms.Write(counts);
			for ( byte v = 0; v < 15; v++ )
			{
				ms.WriteByte(v);
			}
		}

		var sampling = s.LumaSampling >= 0 ? s.LumaSampling : s.Sraw == 1 ? 0x21 : 0x22;
		ms.Write([0xFF, 0xC3, 0, 17, Precision, (byte) ( s.FrameHeight >> 8 ), (byte) s.FrameHeight,
			(byte) ( s.FrameWidth >> 8 ), (byte) s.FrameWidth, 3, 1, (byte) sampling, 0, 2, 0x11, 0, 3, 0x11, 0]);
		if ( s.Restart > 0 )
		{
			ms.Write([0xFF, 0xDD, 0, 4, (byte) ( s.Restart >> 8 ), (byte) s.Restart]);
		}

		ms.Write([0xFF, 0xDA, 0, 12, 3, 1, 0x00, 2, 0x11, 3, 0x11, (byte) s.Predictor, 0, (byte) s.PointTransform]);

		var bits = new Bits();
		var first = new int[clrs];
		Array.Fill(first, 1 << ( Precision - s.PointTransform - 1 ));
		var previousLuma = 0;
		var restarts = 0;
		for ( var unit = 0; unit < s.Units * s.Rows; unit++ )
		{
			if ( s.Restart > 0 && unit > 0 && unit % s.Restart == 0 )
			{
				bits.Marker(0xD0 + ( restarts++ % 8 ));
				Array.Fill(first, 1 << ( Precision - s.PointTransform - 1 ));
			}

			var column = unit % s.Units;
			for ( var c = 0; c < clrs; c++ )
			{
				var isLuma = c <= s.Sraw;
				var index = ( unit * clrs ) + c;
				var prediction = isLuma && ( column | c ) != 0 ? previousLuma
					: column != 0 ? samples[index - clrs]
					: first[c];
				var diff = samples[index] - prediction;
				var category = 0;
				while ( ( 1 << category ) <= Math.Abs(diff) )
				{
					category++;
				}

				bits.Write(category, 4);
				if ( category > 0 )
				{
					bits.Write(diff < 0 ? diff + ( ( 1 << category ) - 1 ) : diff, category);
				}

				if ( isLuma )
				{
					previousLuma = samples[index];
				}

				if ( column == 0 && ( c == 0 || !isLuma ) )
				{
					first[c] = samples[index];
				}
			}
		}

		ms.Write(bits.ToArray());
		ms.Write([0xFF, 0xD9]);
		return ms.ToArray();
	}

	private static byte[] Cr2(byte[] jpeg, List<Entry>? maker = null, List<Entry>? ifd0 = null)
	{
		var tiff = new SyntheticTiff();
		tiff.Append([(byte) 'C', (byte) 'R', 2, 0, 0, 0, 0, 0]);
		var stripOffset = tiff.Append(jpeg);
		tiff.Append(new byte[700]);
		var entries = new List<Entry>
		{
			SyntheticNef.Short(274, 1),
			SyntheticNef.Long(273, (uint) stripOffset),
			SyntheticNef.Long(279, (uint) jpeg.Length),
			SyntheticNef.Ascii(271, "Canon"),
			SyntheticNef.Ascii(272, "Canon EOS SRAW")
		};
		if ( ifd0 != null )
		{
			entries.AddRange(ifd0);
		}

		if ( maker != null )
		{
			var makerOffset = tiff.WriteIfd(maker);
			var exif = tiff.WriteIfd(
			[
				SyntheticTiff.Pointer(37500, 7, (uint) SyntheticTiff.IfdLength(maker), makerOffset)
			]);
			entries.Add(SyntheticTiff.Pointer(34665, 4, 1, exif));
		}

		return tiff.Finish(tiff.WriteIfd(entries));
	}

	/// <summary>Luma y, and chroma that is the same in every unit unless given</summary>
	private static ushort[] Units(int units, int rows, int sraw, Func<int, int, int, int> luma,
		Func<int, int, int> cb, Func<int, int, int> cr)
	{
		var clrs = 3 + sraw;
		var samples = new ushort[units * rows * clrs];
		for ( var r = 0; r < rows; r++ )
		{
			for ( var u = 0; u < units; u++ )
			{
				var i = ( ( r * units ) + u ) * clrs;
				for ( var c = 0; c <= sraw; c++ )
				{
					samples[i + c] = (ushort) luma(r, u, c);
				}

				samples[i + clrs - 2] = (ushort) ( Centre + cb(r, u) );
				samples[i + clrs - 1] = (ushort) ( Centre + cr(r, u) );
			}
		}

		return samples;
	}

	private static List<Entry> Maker(uint modelId, string? firmware = null, ushort[]? colorData = null,
		ushort[]? sensor = null)
	{
		var maker = new List<Entry> { SyntheticNef.Long(0x10, modelId) };
		if ( firmware != null )
		{
			maker.Add(SyntheticNef.Ascii(7, firmware));
		}

		if ( colorData != null )
		{
			maker.Add(SyntheticNef.Short(0x4001, colorData));
		}

		if ( sensor != null )
		{
			maker.Add(SyntheticNef.Short(0xE0, sensor));
		}

		return maker;
	}

	private static byte[] FlatFile(int sraw, ushort luma, List<Entry>? maker, int units = 4, int rows = 2)
	{
		var height = rows * ( sraw == 1 ? 1 : 2 );
		var samples = Units(units, rows, sraw, ( _, _, _ ) => luma, ( _, _ ) => 0, ( _, _ ) => 0);
		return Cr2(Jpeg(samples, new Scan(units, rows, sraw, units * 2, height)), maker);
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(3)]
	public void Jpeg_SubsampledFrame_IsReadUnitByUnit(int sraw)
	{
		var samples = Units(5, 3, sraw, ( r, u, c ) => 3000 + ( r * 700 ) + ( u * 90 ) + ( c * 13 ),
			( r, u ) => ( u * 11 ) - ( r * 5 ), ( r, u ) => ( r * 7 ) - ( u * 3 ));
		var data = Jpeg(samples, new Scan(5, 3, sraw, 10, sraw == 1 ? 3 : 6));
		var jpeg = LosslessJpegDecoder.Decode(data, 0, data.Length);
		Assert.AreEqual(sraw, jpeg.Subsampling);
		Assert.AreEqual(3 + sraw, jpeg.Components);
		Assert.AreEqual(5, jpeg.FrameWidth);
		Assert.AreEqual(3, jpeg.Height);
		Assert.AreSequenceEqual(samples, jpeg.Samples);
	}

	[TestMethod]
	public void Jpeg_Restarts_ResetThePredictions()
	{
		var samples = Units(6, 4, 1, ( r, u, c ) => 4000 + ( ( ( r * 6 ) + u ) * 40 ) + c,
			( r, u ) => u, ( r, u ) => -u);
		var data = Jpeg(samples, new Scan(6, 4, 1, 12, 4, Restart: 5));
		Assert.AreSequenceEqual(samples, LosslessJpegDecoder.Decode(data, 0, data.Length).Samples);
	}

	[TestMethod]
	public void Jpeg_UnsupportedSubsampling_IsRejected()
	{
		var samples = new ushort[4 * 2 * 4];
		foreach ( var sampling in new[] { 0x12, 0x41 } )
		{
			var data = Jpeg(samples, new Scan(4, 2, 1, 8, 2, LumaSampling: sampling));
			Assert.ThrowsExactly<NotSupportedException>(() => LosslessJpegDecoder.Decode(data, 0, data.Length));
		}

		var odd = Jpeg(samples, new Scan(4, 2, 1, 7, 2));
		Assert.ThrowsExactly<NotSupportedException>(() => LosslessJpegDecoder.Decode(odd, 0, odd.Length));
		var predictor = Jpeg(samples, new Scan(4, 2, 1, 8, 2, Predictor: 4));
		Assert.ThrowsExactly<NotSupportedException>(() => LosslessJpegDecoder.Decode(predictor, 0, predictor.Length));
		var missing = Jpeg(samples, new Scan(4, 2, 1, 8, 2, OmitChromaTable: true));
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode(missing, 0, missing.Length));
	}

	[TestMethod]
	public void Jpeg_PointTransform_ShiftsTheSamplesBack()
	{
		var samples = Units(2, 1, 1, ( _, u, c ) => 100 + u + c, ( _, _ ) => 0, ( _, _ ) => 0);
		var data = Jpeg(samples, new Scan(2, 1, 1, 4, 1, PointTransform: 2));
		var decoded = LosslessJpegDecoder.Decode(data, 0, data.Length).Samples;
		Assert.AreSequenceEqual(samples.Select(v => (ushort) ( v << 2 )).ToArray(), decoded);
	}

	[TestMethod]
	public void Jpeg_Huge_IsRejected()
	{
		var data = Jpeg(new ushort[16], new Scan(2, 2, 1, 4, 2));
		var sof = Array.IndexOf(data, (byte) 0xC3);
		data[sof + 4] = 0xFF;
		data[sof + 5] = 0xFF;
		data[sof + 6] = 0xFF;
		data[sof + 7] = 0xFE;
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode(data, 0, data.Length));
	}

	[TestMethod]
	public void Decode_FlatImage_OfAnOlderModel_SubtractsTheLumaOffset()
	{
		var raw = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000190)));
		Assert.IsTrue(raw.IsDemosaiced);
		Assert.AreEqual(8, raw.Width);
		Assert.AreEqual(2, raw.Height);
		Assert.AreEqual(16383, raw.WhiteLevel);
		Assert.IsTrue(raw.Mosaic.All(v => v == 7488));
		Assert.AreEqual("Canon", raw.Make);
	}

	[TestMethod]
	public void Decode_FlatImage_OfAScaledChromaModel_UsesItsWeights()
	{
		var raw = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000250)));
		Assert.AreSequenceEqual(new ushort[] { 8011, 7991, 8014 }, raw.Mosaic[..3]);
		// the larger chroma offset of the 2x2 layout
		var four = Cr2Decoder.Decode(FlatFile(3, 8000, Maker(0x80000250)));
		Assert.AreSequenceEqual(new ushort[] { 8022, 7983, 8028 }, four.Mosaic[..3]);
	}

	[TestMethod]
	public void Decode_FirmwareAndModel_ChooseTheChromaOffset()
	{
		// the 5D Mark II changed after firmware 1.0.6, the newest bodies always use the other one
		var newer = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000218, "Firmware Version 1.0.7")));
		Assert.AreEqual(8002, newer.Mosaic[0]);
		foreach ( var firmware in new[] { "Firmware Version 1.0.6", "none", null, "2" } )
		{
			var older = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000218, firmware)));
			Assert.AreEqual(firmware == "2" ? 8002 : 8011, older.Mosaic[0], firmware);
		}

		var newest = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000287)));
		Assert.AreEqual(8002, newest.Mosaic[0]);
	}

	[TestMethod]
	public void Decode_WithoutMakerNote_UsesTheOldestConversion()
	{
		var raw = Cr2Decoder.Decode(FlatFile(1, 8000, null));
		Assert.AreEqual(7488, raw.Mosaic[0]);
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Decode_LumaOfAll_Pixels_IsPlacedByUnitPosition()
	{
		// a 2x2 unit: luma 0 and 1 on the top row, 2 and 3 below it
		var samples = Units(2, 2, 3, ( r, u, c ) => 1000 + ( ( ( r * 2 ) + u ) * 100 ) + ( c * 10 ),
			( _, _ ) => 0, ( _, _ ) => 0);
		var raw = Cr2Decoder.Decode(Cr2(Jpeg(samples, new Scan(2, 2, 3, 4, 4)), Maker(0x80000190)));
		Assert.AreEqual(4, raw.Width);
		Assert.AreEqual(4, raw.Height);
		for ( var r = 0; r < 2; r++ )
		{
			for ( var u = 0; u < 2; u++ )
			{
				for ( var c = 0; c < 4; c++ )
				{
					var x = ( u * 2 ) + ( c & 1 );
					var y = ( r * 2 ) + ( c >> 1 );
					Assert.AreEqual(1000 + ( ( ( r * 2 ) + u ) * 100 ) + ( c * 10 ) - 512, raw.Mosaic[( ( ( y * 4 ) + x ) * 3 )]);
				}
			}
		}
	}

	[TestMethod]
	public void Decode_Chroma_IsInterpolatedBetweenUnits()
	{
		// red is luma plus Cr in the old conversion: three units of 2 pixels with Cr 100, 300, 500
		var samples = Units(3, 1, 1, ( _, _, _ ) => 5000, ( _, _ ) => 0, ( _, u ) => 100 + ( u * 200 ));
		var raw = Cr2Decoder.Decode(Cr2(Jpeg(samples, new Scan(3, 1, 1, 6, 1)), Maker(0x80000190)));
		var red = Enumerable.Range(0, 6).Select(x => (int) raw.Mosaic[x * 3] - 4488).ToArray();
		// the last column has nothing to its right and repeats the one before
		Assert.AreSequenceEqual(HorizontalRamp, red);
	}

	[TestMethod]
	public void Decode_Chroma_IsInterpolatedBetweenRows()
	{
		var samples = Units(1, 2, 3, ( _, _, _ ) => 5000, ( _, _ ) => 0, ( r, _ ) => r == 0 ? 100 : 300);
		var raw = Cr2Decoder.Decode(Cr2(Jpeg(samples, new Scan(1, 2, 3, 2, 4)), Maker(0x80000190)));
		var red = Enumerable.Range(0, 4).Select(y => (int) raw.Mosaic[y * 2 * 3] - 4488).ToArray();
		// row 1 lies between two rows with chroma, row 3 is the last one and repeats row 2
		Assert.AreSequenceEqual(VerticalRamp, red);
	}

	[TestMethod]
	public void Decode_WhiteBalanceData_ScalesThePlanesAndGivesTheNeutral()
	{
		var colorData = new ushort[692];
		colorData[63] = 2000;
		colorData[64] = 1000;
		colorData[65] = 1000;
		colorData[66] = 500;
		colorData[0x4e] = 800;
		colorData[0x4f] = 1000;
		colorData[0x50] = 1000;
		colorData[0x51] = 400;
		var raw = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000190, colorData: colorData)));
		var scale = 1000f / 1024f;
		var red = (int) (ushort) ( 800 * scale );
		var green = (int) (ushort) ( 1000 * scale );
		var blue = (int) (ushort) ( 400 * scale );
		Assert.AreEqual(7488 * red >> 10, raw.Mosaic[0]);
		Assert.AreEqual(7488 * green >> 10, raw.Mosaic[1]);
		Assert.AreEqual(7488 * blue >> 10, raw.Mosaic[2]);
		Assert.AreSequenceEqual(new[] { 0.5, 1, 2 }, raw.AsShotNeutral!);
	}

	[TestMethod]
	public void Decode_ColorDataOfEveryLayout_IsFound()
	{
		foreach ( var count in new[] { 674, 692, 702, 1227, 1250, 1251, 1337, 1338, 1346, 1273, 1275, 1312, 1313, 1316, 1506, 1560, 1592, 1353, 1602, 1111 } )
		{
			var colorData = new ushort[count];
			var raw = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000190, colorData: colorData)));
			// all zero gains cannot be inverted: the planes are only clipped
			Assert.AreEqual(count == 1111 ? 7488 : 0, raw.Mosaic[0], count.ToString());
		}

		// a block that is too short for the index it should be read at
		var tooShort = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000190, colorData: new ushort[80])));
		Assert.AreEqual(7488, tooShort.Mosaic[0]);
	}

	[TestMethod]
	public void Decode_SensorSizeSmallerThanTheScan_CropsToIt()
	{
		var maker = Maker(0x80000190, sensor: [0, 6, 1, 0, 0, 0, 0, 0, 0]);
		var raw = Cr2Decoder.Decode(FlatFile(1, 8000, maker));
		Assert.AreEqual(6, raw.Width);
		Assert.AreEqual(1, raw.Height);
		Assert.HasCount(18, raw.Mosaic);

		foreach ( var sensor in new ushort[][] { [0, 99, 2], [0, 0, 2], [0, 8, 2], [0, 6] } )
		{
			var same = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000190, sensor: sensor)));
			Assert.AreEqual(8, same.Width);
		}
	}

	[TestMethod]
	public void Decode_Slices_AreJoinedBeforeTheConversion()
	{
		// two slices of two units: the data holds the left slice of every row, then the right
		const int sraw = 1;
		var full = Units(4, 2, sraw, ( r, u, c ) => 2000 + ( r * 500 ) + ( u * 50 ) + c,
			( _, _ ) => 0, ( _, _ ) => 0);
		var clrs = 3 + sraw;
		var streamed = new ushort[full.Length];
		var at = 0;
		for ( var slice = 0; slice < 2; slice++ )
		{
			for ( var r = 0; r < 2; r++ )
			{
				for ( var s = 0; s < 2 * clrs; s++ )
				{
					streamed[at++] = full[( r * 4 * clrs ) + ( slice * 2 * clrs ) + s];
				}
			}
		}

		var jpeg = Jpeg(streamed, new Scan(2, 4, sraw, 4, 4));
		// the slice tag is three values: slices before the last, their width in samples, the last width
		var sliced = Cr2(jpeg, Maker(0x80000190),
			[SyntheticNef.Short(0xC640, 1, (ushort) ( 2 * clrs ), (ushort) ( 2 * clrs ))]);
		var raw = Cr2Decoder.Decode(sliced);
		Assert.AreEqual(8, raw.Width);
		Assert.AreEqual(2, raw.Height);
		// luma of the third unit of the second row
		Assert.AreEqual(2000 + 500 + ( 2 * 50 ) + 0 - 512, raw.Mosaic[( ( ( 1 * 8 ) + 4 ) * 3 )]);
	}

	private static readonly ushort[][] UnusableSensors =
		[[0, 8, 99], [0, 8, 0], [0, 99, 2], [0, 0, 2], [0, 8, 2], [0, 6]];

	[TestMethod]
	public void Decode_SensorSizeThatCannotBeUsed_IsIgnored()
	{
		foreach ( var sensor in UnusableSensors )
		{
			var raw = Cr2Decoder.Decode(FlatFile(1, 8000, Maker(0x80000190, sensor: sensor)));
			Assert.AreEqual(8, raw.Width);
		}
	}

	[TestMethod]
	public void Decode_WithoutNames_UsesTheDefaults()
	{
		var file = FlatFile(1, 8000, Maker(0x80000190));
		SyntheticTiff.RenameTag(file, 271);
		SyntheticTiff.RenameTag(file, 272);
		var raw = Cr2Decoder.Decode(file);
		Assert.AreEqual("Canon", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
	}

	[TestMethod]
	[DataRow(0xC8)]
	[DataRow(0xCC)]
	public void Jpeg_MarkersThatAreNotFrameTypes_AreSkipped(int marker)
	{
		var samples = Units(2, 1, 1, ( _, _, _ ) => 4000, ( _, _ ) => 0, ( _, _ ) => 0);
		var data = Jpeg(samples, new Scan(2, 1, 1, 4, 1));
		byte[] extra = [0xFF, (byte) marker, 0, 2];
		byte[] withMarker = [.. data[..2], .. extra, .. data[2..]];
		Assert.AreSequenceEqual(samples,
			LosslessJpegDecoder.Decode(withMarker, 0, withMarker.Length).Samples);
	}

	[TestMethod]
	public void Jpeg_WithoutTheLumaTable_IsRejected()
	{
		var data = Jpeg(new ushort[2 * 4], new Scan(2, 1, 1, 4, 1, OmitLumaTable: true));
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode(data, 0, data.Length));
	}
}
