using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Codecs;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>The lossless JPEG decoder with every predictor, restart intervals and broken streams</summary>
[TestClass]
public sealed class LosslessJpegTest
{
	private const int Width = 8;
	private const int Height = 6;

	private static byte[] Segment(byte marker, params byte[] body)
	{
		var length = body.Length + 2;
		return [0xFF, marker, ( byte ) ( length >> 8 ), ( byte ) length, .. body];
	}

	/// <summary>17 symbols (categories 0-16), all with a five bit code</summary>
	private static byte[] Dht(int id = 0, int symbols = 17)
	{
		var counts = new byte[16];
		counts[4] = ( byte ) symbols;
		var body = new List<byte> { ( byte ) id };
		body.AddRange(counts);
		for ( var s = 0; s < symbols; s++ )
		{
			body.Add(( byte ) s);
		}

		return Segment(0xC4, body.ToArray());
	}

	private static byte[] Sof(int precision, int height, int width, int components,
		byte sampling = 0x11, byte marker = 0xC3)
	{
		var body = new List<byte>
		{
			(byte) precision, (byte) ( height >> 8 ), (byte) height, (byte) ( width >> 8 ),
			(byte) width, (byte) components
		};
		for ( var c = 1; c <= components; c++ )
		{
			body.AddRange([( byte ) c, sampling, 0]);
		}

		return Segment(marker, body.ToArray());
	}

	private static byte[] Sos(int components, int predictor, int pointTransform, int table = 0)
	{
		var body = new List<byte> { ( byte ) components };
		for ( var c = 1; c <= components; c++ )
		{
			body.AddRange([( byte ) c, ( byte ) ( table << 4 )]);
		}

		body.AddRange([( byte ) predictor, 0, ( byte ) pointTransform]);
		return Segment(0xDA, body.ToArray());
	}

	private static int Predict(ushort[] samples, int m, int c, int components, int width,
		int predictor, int segmentStart, int initial)
	{
		var idx = ( m * components ) + c;
		if ( m == segmentStart )
		{
			return initial;
		}

		var stride = width * components;
		if ( m - segmentStart < width )
		{
			return samples[idx - components];
		}

		if ( m % width == 0 )
		{
			return samples[idx - stride];
		}

		int ra = samples[idx - components], rb = samples[idx - stride],
			rc = samples[idx - stride - components];
		return predictor switch
		{
			2 => rb,
			3 => rc,
			4 => ra + rb - rc,
			5 => ra + ( ( rb - rc ) >> 1 ),
			6 => rb + ( ( ra - rc ) >> 1 ),
			7 => ( ra + rb ) >> 1,
			_ => ra
		};
	}

	private static byte[] Scan(ushort[] samples, int width, int height, int components,
		int precision, int predictor, int pointTransform, int restart)
	{
		var bits = new List<bool>();

		void Write(int value, int length)
		{
			for ( var i = length - 1; i >= 0; i-- )
			{
				bits.Add(( ( value >> i ) & 1 ) == 1);
			}
		}

		var output = new List<byte>();

		void Flush()
		{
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

				output.Add(( byte ) b);
				if ( b == 0xFF )
				{
					output.Add(0);
				}
			}

			bits.Clear();
		}

		var shifted = samples.Select(s => ( ushort ) ( s >> pointTransform )).ToArray();
		var initial = 1 << ( precision - pointTransform - 1 );
		var segmentStart = 0;
		var restartNumber = 0;
		for ( var m = 0; m < width * height; m++ )
		{
			if ( restart > 0 && m > 0 && m % restart == 0 )
			{
				Flush();
				output.AddRange([0xFF, ( byte ) ( 0xD0 + ( restartNumber++ & 7 ) )]);
				segmentStart = m;
			}

			for ( var c = 0; c < components; c++ )
			{
				var prediction = Predict(shifted, m, c, components, width, predictor, segmentStart,
					initial);
				var diff = ( shifted[( m * components ) + c] - prediction ) & 0xFFFF;
				if ( diff >= 32768 )
				{
					diff -= 65536;
				}

				var magnitude = Math.Abs(diff);
				var category = 0;
				while ( ( 1 << category ) <= magnitude )
				{
					category++;
				}

				Write(category, 5);
				if ( category is > 0 and < 16 )
				{
					Write(diff < 0 ? diff + ( ( 1 << category ) - 1 ) : diff, category);
				}
			}
		}

		Flush();
		return output.ToArray();
	}

	private static byte[] Soi => [0xFF, 0xD8];
	private static byte[] Eoi => [0xFF, 0xD9];

	private static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

	private static ushort[] Samples(int components, int precision = 12, int width = Width,
		int height = Height)
	{
		var max = ( 1 << precision ) - 1;
		var samples = new ushort[width * height * components];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) Math.Min(max, 300 + ( ( i * 37 ) % 400 ) + ( ( i / 9 ) % 5 * 20 ));
		}

		return samples;
	}

	private static byte[] Jpeg(ushort[] samples, int components, int precision = 12,
		int predictor = 1, int pointTransform = 0, int restart = 0, int width = Width,
		int height = Height)
	{
		var dri = restart > 0 ? Segment(0xDD, ( byte ) ( restart >> 8 ), ( byte ) restart) : [];
		return Join(Soi, Dht(), Sof(precision, height, width, components), dri,
			Sos(components, predictor, pointTransform),
			Scan(samples, width, height, components, precision, predictor, pointTransform, restart),
			Eoi);
	}

	private static LosslessJpegDecoder.Result Decode(byte[] jpeg) =>
		LosslessJpegDecoder.Decode(jpeg, 0, jpeg.Length);

	[TestMethod]
	[DataRow(1, 1)]
	[DataRow(2, 1)]
	[DataRow(3, 2)]
	[DataRow(4, 1)]
	[DataRow(5, 2)]
	[DataRow(6, 1)]
	[DataRow(7, 2)]
	public void Predictors_RoundTrip(int predictor, int components)
	{
		var samples = Samples(components);
		var result = Decode(Jpeg(samples, components, predictor: predictor));
		Assert.AreEqual(Width, result.FrameWidth);
		Assert.AreEqual(Height, result.Height);
		Assert.AreEqual(components, result.Components);
		Assert.AreSequenceEqual(samples, result.Samples);
	}

	[TestMethod]
	public void PointTransform_ShiftsTheSamplesBack()
	{
		var samples = Samples(1).Select(s => ( ushort ) ( s & ~3 )).ToArray();
		var result = Decode(Jpeg(samples, 1, pointTransform: 2));
		Assert.AreSequenceEqual(samples, result.Samples);
	}

	[TestMethod]
	public void SixteenBit_DifferenceOf32768_UsesTheSpecialSymbol()
	{
		var samples = new ushort[Width * Height];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( i % 2 == 0 ? 0 : 32768 );
		}

		Assert.AreSequenceEqual(samples, Decode(Jpeg(samples, 1, 16)).Samples);
	}

	[TestMethod]
	public void RestartIntervals_ResetThePredictor()
	{
		var samples = Samples(1);
		var result = Decode(Jpeg(samples, 1, restart: 16));
		Assert.AreSequenceEqual(samples, result.Samples);
	}

	[TestMethod]
	public void StrayBytesAndMarkersBetweenSegments_AreSkipped()
	{
		var samples = Samples(1);
		var jpeg = Join(Soi, [0x00, 0xFF, 0xFF, 0xFF, 0x01, 0xFF, 0xD0, 0xFF, 0xD8],
			Dht(), Segment(0xE0, 1, 2, 3), Sof(12, Height, Width, 1), Sos(1, 1, 0),
			Scan(samples, Width, Height, 1, 12, 1, 0, 0), Eoi);
		Assert.AreSequenceEqual(samples, Decode(jpeg).Samples);
	}

	[TestMethod]
	public void Offset_IsRespected()
	{
		var samples = Samples(1);
		var jpeg = Jpeg(samples, 1);
		var padded = Join(new byte[10], jpeg, new byte[10]);
		Assert.AreSequenceEqual(samples, LosslessJpegDecoder.Decode(padded, 10, jpeg.Length).Samples);
	}

	[TestMethod]
	public void NotAJpeg_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode(new byte[8], 0, 8));
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode([0xFF, 0xD8], 0, 2));
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode(new byte[8], 4, 8));
		Assert.ThrowsExactly<InvalidDataException>(() => LosslessJpegDecoder.Decode(new byte[8], -1, 4));
	}

	[TestMethod]
	public void MissingScan_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Decode(Join(Soi, Dht(), Sof(12, Height, Width, 1), Eoi)));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Decode(Join(Soi, Dht(), Sof(12, Height, Width, 1), new byte[8])));
	}

	[TestMethod]
	public void BadSegmentLength_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Decode(Join(Soi, [0xFF, 0xC4, 0xFF, 0xF0], new byte[20])));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Decode(Join(Soi, [0xFF, 0xC4, 0x00, 0x01], new byte[20])));
	}

	[TestMethod]
	public void NonLosslessProcess_IsNotSupported()
	{
		var jpeg = Join(Soi, Sof(8, Height, Width, 1, marker: 0xC0), Eoi, new byte[8]);
		Assert.ThrowsExactly<NotSupportedException>(() => Decode(jpeg));
	}

	[TestMethod]
	[DataRow(12, 0, 8, 6)]
	[DataRow(12, 5, 8, 6)]
	[DataRow(1, 1, 8, 6)]
	[DataRow(17, 1, 8, 6)]
	[DataRow(12, 1, 0, 6)]
	[DataRow(12, 1, 8, 0)]
	public void InvalidFrame_Throws(int precision, int components, int width, int height)
	{
		var jpeg = Join(Soi, Sof(precision, height, width, components), Eoi, new byte[8]);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void SubsampledComponents_AreNotSupported()
	{
		var jpeg = Join(Soi, Sof(12, Height, Width, 3, 0x12), Eoi, new byte[8]);
		Assert.ThrowsExactly<NotSupportedException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void ScanBeforeFrame_Throws()
	{
		var jpeg = Join(Soi, Dht(), Sos(1, 1, 0), new byte[16], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void ScanWithFewerComponentsThanTheFrame_IsNotSupported()
	{
		var jpeg = Join(Soi, Dht(), Sof(12, Height, Width, 2), Sos(1, 1, 0), new byte[16], Eoi);
		Assert.ThrowsExactly<NotSupportedException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void BrokenHuffmanTables_Throw()
	{
		var badId = Join(Soi, Dht(5), Sof(12, Height, Width, 1), Sos(1, 1, 0), new byte[16], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(badId));

		// counts claim more symbols than the segment holds
		var counts = new byte[16];
		counts[7] = 200;
		var tooLong = Join(Soi, Segment(0xC4, [0, .. counts, 1, 2, 3]), Sof(12, Height, Width, 1),
			Sos(1, 1, 0), new byte[16], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(tooLong));
		counts[7] = 255;
		counts[8] = 255;
		var tooMany = Join(Soi, Segment(0xC4, [0, .. counts, .. new byte[600]]),
			Sof(12, Height, Width, 1), Sos(1, 1, 0), new byte[16], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(tooMany));
	}

	[TestMethod]
	public void MissingTableForTheScan_Throws()
	{
		var jpeg = Join(Soi, Dht(0), Sof(12, Height, Width, 1), Sos(1, 1, 0, 2), new byte[32], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void ImplausibleDimensions_Throw()
	{
		var jpeg = Join(Soi, Dht(), Sof(12, 65535, 65535, 4), Sos(4, 1, 0), new byte[32], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void CodesThatAreNotInTheTable_Throw()
	{
		// a table with one code (00000) and a stream of ones
		var counts = new byte[16];
		counts[4] = 1;
		var table = Segment(0xC4, [0, .. counts, 0]);
		var jpeg = Join(Soi, table, Sof(12, Height, Width, 1), Sos(1, 1, 0),
			[0xFF, 0x00, 0xFF, 0x00, 0xFF, 0x00, 0xFF, 0x00, 0xFF, 0x00], Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void TruncatedAndInterruptedData_Throw()
	{
		var samples = Samples(1);
		var full = Jpeg(samples, 1);
		var scanStart = Join(Soi, Dht(), Sof(12, Height, Width, 1), Sos(1, 1, 0)).Length;
		// data that stops after a few bytes, without end marker
		var truncated = full[..( scanStart + 4 )];
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(truncated));

		// a marker where more data is needed
		var interrupted = Join(full[..( scanStart + 4 )], Eoi, new byte[16]);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(interrupted));
	}

	[TestMethod]
	public void RestartIntervalWithoutMarkers_Throws()
	{
		var samples = Samples(1);
		var jpeg = Join(Soi, Dht(), Sof(12, Height, Width, 1), Segment(0xDD, 0, 16),
			Sos(1, 1, 0), Scan(samples, Width, Height, 1, 12, 1, 0, 0), Eoi);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void Decode_EndMarkerBeforeAnyScan_Throws()
	{
		byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xD9, 0, 0];
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void Decode_ScanThatEndsOnAnEscapeByte_Throws()
	{
		var full = Jpeg(Samples(1), 1);
		var scanStart = Join(Soi, Dht(), Sof(12, Height, Width, 1), Sos(1, 1, 0)).Length;
		// the file stops on a 0xFF that cannot be the start of a stuffed byte or a marker
		var jpeg = Join(full[..( scanStart + 4 )], [0xFF]);
		Assert.ThrowsExactly<InvalidDataException>(() => Decode(jpeg));
	}

	[TestMethod]
	public void Decode_MarkersThatAreNoFrameTypes_AreSkipped()
	{
		// 0xC8 and 0xCC sit in the SOF range but are not frame types
		var samples = Samples(1);
		var jpeg = Join(Soi, Segment(0xC8, 0, 0), Segment(0xCC, 0, 0), Dht(),
			Sof(12, Height, Width, 1), Sos(1, 1, 0),
			Scan(samples, Width, Height, 1, 12, 1, 0, 0), Eoi);
		Assert.AreSequenceEqual(samples, Decode(jpeg).Samples);
	}

	[TestMethod]
	public void Decode_ApplicationAndCommentSegments_AreSkipped()
	{
		var samples = Samples(1);
		var jpeg = Join(Soi, Segment(0xE0, 1, 2, 3), Segment(0xFE, 4, 5), Dht(),
			Sof(12, Height, Width, 1), Sos(1, 1, 0),
			Scan(samples, Width, Height, 1, 12, 1, 0, 0), Eoi);
		Assert.AreSequenceEqual(samples, Decode(jpeg).Samples);
	}
}
