using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Codecs;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>
///     Baseline JPEG as found in the tiles of lossy DNG. The pictures are made of blocks with
///     a DC coefficient only, so every pixel of a block has the value the test asked for.
/// </summary>
[TestClass]
public sealed class BaselineJpegTest
{
	private sealed class Bits
	{
		public readonly List<byte> Bytes = [];
		private int _used;

		public void Put(int value, int count)
		{
			for ( var i = count - 1; i >= 0; i-- )
			{
				if ( _used == 0 )
				{
					Bytes.Add(0);
				}

				if ( ( ( value >> i ) & 1 ) != 0 )
				{
					Bytes[^1] |= (byte) ( 0x80 >> _used );
				}

				if ( ++_used == 8 )
				{
					_used = 0;
					if ( Bytes[^1] == 0xff )
					{
						// a data byte that looks like a marker start is followed by a zero
						Bytes.Add(0);
					}
				}
			}
		}

		/// <summary>Pads the last byte with ones, as a restart marker requires</summary>
		public void Flush()
		{
			if ( _used > 0 )
			{
				Bytes[^1] |= (byte) ( 0xff >> _used );
				if ( Bytes[^1] == 0xff )
				{
					Bytes.Add(0);
				}

				_used = 0;
			}

		}
	}

	internal sealed record Options(
		int Width,
		int Height,
		(int H, int V)[] Sampling,
		Func<int, int, int, int> Value,
		int Restart = 0,
		int Adobe = -1,
		byte[]? Ids = null,
		bool WideQuant = false,
		int Sof = 0xc0,
		int Precision = 8,
		int[]? Ac = null);

	private static byte[] Segment(int marker, byte[] body)
	{
		var result = new List<byte> { 0xff, (byte) marker, (byte) ( ( body.Length + 2 ) >> 8 ),
			(byte) ( body.Length + 2 ) };
		result.AddRange(body);
		return result.ToArray();
	}

	private static int Category(int value) => value == 0 ? 0 : 32 - int.LeadingZeroCount(Math.Abs(value));

	internal static byte[] Jpeg(Options o)
	{
		var n = o.Sampling.Length;
		var hMax = o.Sampling.Max(s => s.H);
		var vMax = o.Sampling.Max(s => s.V);
		var ids = o.Ids ?? Enumerable.Range(1, n).Select(i => (byte) i).ToArray();
		var file = new List<byte> { 0xff, 0xd8 };
		if ( o.Adobe >= 0 )
		{
			file.AddRange(Segment(0xee, [.."Adobe"u8.ToArray(), 0, 100, 0, 0, 0, 0, (byte) o.Adobe]));
		}

		file.AddRange(Segment(0xe1, [1, 2, 3]));
		file.AddRange(Segment(0xdb, o.WideQuant
			? [0x10, .. Enumerable.Repeat(new byte[] { 0, 1 }, 64).SelectMany(x => x)]
			: [0, .. Enumerable.Repeat((byte) 1, 64)]));
		var frame = new List<byte>
		{
			(byte) o.Precision, (byte) ( o.Height >> 8 ), (byte) o.Height, (byte) ( o.Width >> 8 ),
			(byte) o.Width, (byte) n
		};
		for ( var i = 0; i < n; i++ )
		{
			frame.AddRange([ids[i], (byte) ( ( o.Sampling[i].H << 4 ) | o.Sampling[i].V ), 0]);
		}

		file.AddRange(Segment(o.Sof, frame.ToArray()));
		// twelve DC categories of four bits each, and an AC table that only knows end of block
		file.AddRange(Segment(0xc4, [0x00, 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
			.. Enumerable.Range(0, 12).Select(i => (byte) i)]));
		// with a script the AC table has four two bit codes: end of block, a run of 16 zeros,
		// a one bit value and a run of 15 zeros followed by a one bit value
		file.AddRange(o.Ac == null
			? Segment(0xc4, [0x10, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])
			: Segment(0xc4, [0x10, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x00, 0xf0, 0x01, 0xf1]));
		if ( o.Restart > 0 )
		{
			file.AddRange(Segment(0xdd, [(byte) ( o.Restart >> 8 ), (byte) o.Restart]));
		}

		var scan = new List<byte> { (byte) n };
		for ( var i = 0; i < n; i++ )
		{
			scan.AddRange([ids[i], 0x00]);
		}

		scan.AddRange([0, 63, 0]);
		file.AddRange(Segment(0xda, scan.ToArray()));

		var mcusX = ( o.Width + ( 8 * hMax ) - 1 ) / ( 8 * hMax );
		var mcusY = ( o.Height + ( 8 * vMax ) - 1 ) / ( 8 * vMax );
		if ( n == 1 )
		{
			mcusX = ( o.Width + 7 ) / 8;
			mcusY = ( o.Height + 7 ) / 8;
		}

		var predictor = new int[n];
		var bits = new Bits();
		for ( var mcu = 0; mcu < mcusX * mcusY; mcu++ )
		{
			if ( o.Restart > 0 && mcu > 0 && mcu % o.Restart == 0 )
			{
				bits.Flush();
				file.AddRange(bits.Bytes);
				bits.Bytes.Clear();
				file.AddRange([0xff, (byte) ( 0xd0 + ( ( ( mcu / o.Restart ) - 1 ) % 8 ) )]);
				Array.Clear(predictor);
			}

			for ( var c = 0; c < n; c++ )
			{
				var (h, v) = n == 1 ? ( 1, 1 ) : o.Sampling[c];
				for ( var by = 0; by < v; by++ )
				{
					for ( var bx = 0; bx < h; bx++ )
					{
						var value = Math.Clamp(o.Value(c, ( ( mcu % mcusX ) * h ) + bx,
							( ( mcu / mcusX ) * v ) + by), 0, 255);
						var dc = ( value - 128 ) * 8;
						var diff = dc - predictor[c];
						predictor[c] = dc;
						var category = Category(diff);
						bits.Put(category, 4);
						if ( category > 0 )
						{
							bits.Put(diff >= 0 ? diff : diff + ( 1 << category ) - 1, category);
						}

						if ( o.Ac == null )
						{
							bits.Put(0, 1);
							continue;
						}

						foreach ( var code in o.Ac )
						{
							bits.Put(code, 2);
							if ( code >= 2 )
							{
								bits.Put(1, 1);
							}
						}
					}
				}
			}
		}

		bits.Flush();
		file.AddRange(bits.Bytes);
		file.AddRange([0xff, 0xd9]);
		return file.ToArray();
	}

	private static int Pattern(int c, int bx, int by) => ( ( c * 53 ) + ( bx * 29 ) + ( by * 17 ) ) % 200 + 20;

	/// <summary>The value the picture should have at a pixel: the block it falls in</summary>
	private static byte Expected(Options o, int c, int x, int y)
	{
		var hMax = o.Sampling.Max(s => s.H);
		var vMax = o.Sampling.Max(s => s.V);
		var (h, v) = o.Sampling.Length == 1 ? ( 1, 1 ) : o.Sampling[c];
		return (byte) Math.Clamp(o.Value(c, x * h / hMax / 8, y * v / vMax / 8), 0, 255);
	}

	[TestMethod]
	public void Gray_OfAnyFraction_IsDecodedBlockByBlock()
	{
		var o = new Options(20, 13, [( 1, 1 )], Pattern);
		var jpeg = BaselineJpegDecoder.Decode(Jpeg(o), 0, Jpeg(o).Length);
		Assert.AreEqual(1, jpeg.Components);
		Assert.AreEqual(20, jpeg.Width);
		Assert.AreEqual(13, jpeg.Height);
		for ( var y = 0; y < 13; y++ )
		{
			for ( var x = 0; x < 20; x++ )
			{
				Assert.AreEqual(Expected(o, 0, x, y), jpeg.Pixels[( y * 20 ) + x]);
			}
		}
	}

	[TestMethod]
	public void Gray_WithHugeSteps_StuffsFfBytes()
	{
		var stuffed = 0;
		for ( var k = 2; k < 9; k++ )
		{
			// steps between black and white give long runs of ones in the data
			var o = new Options(8 * 20, 8, [( 1, 1 )], ( _, bx, _ ) => bx % k == 0 ? 255 : 0);
			var data = Jpeg(o);
			var scanStart = Array.FindIndex(data, 2, b => b == 0xda) + 10;
			stuffed += data.Skip(scanStart).Zip(data.Skip(scanStart + 1))
				.Count(p => p is { First: 0xff, Second: 0 });
			var pixels = BaselineJpegDecoder.Decode(data, 0, data.Length).Pixels;
			for ( var bx = 0; bx < 20; bx++ )
			{
				Assert.AreEqual(bx % k == 0 ? 255 : 0, pixels[bx * 8]);
			}
		}

		Assert.IsGreaterThan(0, stuffed);
	}

	[TestMethod]
	[DataRow(1, 1, 1, 1, 1, 1)]
	[DataRow(2, 2, 1, 1, 1, 1)]
	[DataRow(2, 1, 1, 1, 1, 1)]
	[DataRow(1, 2, 1, 1, 1, 1)]
	[DataRow(4, 1, 1, 1, 1, 1)]
	public void Colour_Subsampling_RepeatsTheChromaBlocks(int h0, int v0, int h1, int v1, int h2, int v2)
	{
		var o = new Options(19, 21, [( h0, v0 ), ( h1, v1 ), ( h2, v2 )], Pattern, Adobe: 0);
		var data = Jpeg(o);
		var jpeg = BaselineJpegDecoder.Decode(data, 0, data.Length);
		Assert.AreEqual(3, jpeg.Components);
		for ( var y = 0; y < 21; y++ )
		{
			for ( var x = 0; x < 19; x++ )
			{
				for ( var c = 0; c < 3; c++ )
				{
					Assert.AreEqual(Expected(o, c, x, y), jpeg.Pixels[( ( ( y * 19 ) + x ) * 3 ) + c],
						$"{x},{y},{c}");
				}
			}
		}
	}

	[TestMethod]
	public void Colour_YCbCr_IsConvertedToRgb()
	{
		// the three cases that tell the encoding: the Adobe flag, the ids and nothing at all
		foreach ( var (adobe, ids) in new (int, byte[]?)[] { ( 1, null ), ( -1, null ), ( 1, "RGB"u8.ToArray() ) } )
		{
			var o = new Options(8, 8, [( 1, 1 ), ( 1, 1 ), ( 1, 1 )],
				( c, _, _ ) => c switch { 0 => 100, 1 => 128, _ => 200 }, Adobe: adobe, Ids: ids);
			var data = Jpeg(o);
			var pixels = BaselineJpegDecoder.Decode(data, 0, data.Length).Pixels;
			Assert.AreEqual(201, pixels[0]);
			Assert.AreEqual(49, pixels[1]);
			Assert.AreEqual(100, pixels[2]);
		}
	}

	[TestMethod]
	public void Colour_RgbIds_WithoutAdobeMarker_AreKept()
	{
		var o = new Options(8, 8, [( 1, 1 ), ( 1, 1 ), ( 1, 1 )],
			( c, _, _ ) => c switch { 0 => 10, 1 => 20, _ => 30 }, Ids: "RGB"u8.ToArray());
		var data = Jpeg(o);
		Assert.AreSequenceEqual(new byte[] { 10, 20, 30 },
			BaselineJpegDecoder.Decode(data, 0, data.Length).Pixels.Take(3).ToArray());
	}

	[TestMethod]
	public void Gray_Restarts_ResetThePrediction()
	{
		var o = new Options(80, 16, [( 1, 1 )], Pattern, Restart: 3);
		var data = Jpeg(o);
		var jpeg = BaselineJpegDecoder.Decode(data, 0, data.Length);
		for ( var x = 0; x < 80; x += 7 )
		{
			Assert.AreEqual(Expected(o, 0, x, 9), jpeg.Pixels[( 9 * 80 ) + x]);
		}
	}

	[TestMethod]
	public void Gray_WithSixteenBitQuantTable_Decodes()
	{
		var o = new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 77, WideQuant: true);
		var data = Jpeg(o);
		Assert.AreEqual(77, BaselineJpegDecoder.Decode(data, 0, data.Length).Pixels[0]);
	}

	[TestMethod]
	public void Decode_SkipsFillAndStrayBytes()
	{
		var o = new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90);
		var data = Jpeg(o);
		// fill bytes and a stray byte between segments, and a marker that has no length
		var padded = new byte[] { 0xff, 0xd8, 0x00, 0xff, 0xff, 0xff, 0x01 }
			.Concat(data.Skip(2)).ToArray();
		Assert.AreEqual(90, BaselineJpegDecoder.Decode(padded, 0, padded.Length).Pixels[0]);
	}

	[TestMethod]
	public void Gray_WithAcCoefficients_Decodes()
	{
		// one coefficient, a block that ends without an end of block, and zero runs of 16
		foreach ( var ac in new[] { new[] { 2, 0 }, [1, 1, 1, 2, 0], [1, 1, 1, 1], [2, 2, 2, 0] } )
		{
			var o = new Options(16, 8, [( 1, 1 )], ( _, bx, _ ) => 60 + ( bx * 40 ), Ac: ac);
			var data = Jpeg(o);
			Assert.HasCount(256 - 128, BaselineJpegDecoder.Decode(data, 0, data.Length).Pixels);
		}
	}

	[TestMethod]
	public void Gray_AcRunPastTheBlock_IsRejected()
	{
		var data = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90, Ac: [1, 1, 1, 3, 0]));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(data, 0, data.Length));
	}

	[TestMethod]
	public void Decode_TruncatedAnywhere_OnlyFailsCleanly()
	{
		var files = new[]
		{
			Jpeg(new Options(24, 16, [( 1, 1 )], Pattern, Restart: 2, Ac: [2, 1, 0])),
			Jpeg(new Options(32, 16, [( 2, 1 ), ( 1, 1 ), ( 1, 1 )], Pattern, Adobe: 1, Restart: 1))
		};
		foreach ( var file in files )
		{
			// the whole file decodes; every shorter one is rejected or, when only padding is
			// missing, still decodes, but nothing else may be thrown
			Assert.IsNotNull(BaselineJpegDecoder.Decode(file, 0, file.Length));
			for ( var length = 0; length < file.Length; length++ )
			{
				try
				{
					BaselineJpegDecoder.Decode(file, 0, length);
				}
				catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
				{
					// the expected way to reject a short file
				}
			}
		}
	}

	[TestMethod]
	public void Decode_DataEndingOnAnFfByte_IsRejected()
	{
		var data = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var sos = Array.FindIndex(data, 2, b => b == 0xda);
		var cut = data[..( sos + 10 )];
		cut[^1] = 0xff;
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(cut, 0, cut.Length));
	}

	[TestMethod]
	[DataRow(0, 1)]
	[DataRow(1, 0)]
	[DataRow(1, 5)]
	[DataRow(5, 2)]
	public void Colour_SamplingOutOfRange_IsRejected(int h, int v)
	{
		var data = Jpeg(new Options(8, 8, [( h, v ), ( 1, 1 ), ( 1, 1 )], ( _, _, _ ) => 90));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(data, 0, data.Length));
	}

	[TestMethod]
	public void Decode_QuantTableWithAnUnknownId_IsRejected()
	{
		var data = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var dqt = Array.FindIndex(data, 2, b => b == 0xdb);
		data[dqt + 3] = 0x04;
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(data, 0, data.Length));
	}

	[TestMethod]
	public void Decode_Errors_AreReported()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(new byte[8], 0, 8));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(good, 0, 2));
		// progressive and lossless frames
		foreach ( var sof in new[] { 0xc2, 0xc3, 0xc9 } )
		{
			var other = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90, Sof: sof));
			Assert.ThrowsExactly<NotSupportedException>(() => BaselineJpegDecoder.Decode(other, 0, other.Length));
		}

		var twelve = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90, Precision: 12));
		Assert.ThrowsExactly<NotSupportedException>(() => BaselineJpegDecoder.Decode(twelve, 0, twelve.Length));
		var two = Jpeg(new Options(8, 8, [( 1, 1 ), ( 1, 1 )], ( _, _, _ ) => 90));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(two, 0, two.Length));
		var empty = Jpeg(new Options(0, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(empty, 0, empty.Length));
		var badSampling = Jpeg(new Options(8, 8, [( 5, 1 ), ( 1, 1 ), ( 1, 1 )], ( _, _, _ ) => 90));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(badSampling, 0, badSampling.Length));
		// cut off in the entropy coded data
		var cut = Jpeg(new Options(64, 64, [( 1, 1 )], Pattern));
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(cut, 0, cut.Length / 2));
		// no scan at all, a segment longer than the data
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode([0xff, 0xd8, 0xff, 0xd9, 0, 0], 0, 6));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			BaselineJpegDecoder.Decode([0xff, 0xd8, 0xff, 0xdb, 0x01, 0x00, 0, 0], 0, 8));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			BaselineJpegDecoder.Decode([0xff, 0xd8, 0xff, 0xdb, 0x00, 0x01, 0, 0], 0, 8));
	}

	[TestMethod]
	public void Decode_MissingTables_AreReported()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		// the table definitions are the segments with markers 0xdb and 0xc4; turn them into
		// comments (0xfe) which the decoder skips
		foreach ( var marker in new[] { 0xdb, 0xc4 } )
		{
			var broken = (byte[]) good.Clone();
			for ( var i = 2; i + 1 < broken.Length; i++ )
			{
				if ( broken[i] == 0xff && broken[i + 1] == marker )
				{
					broken[i + 1] = 0xfe;
				}
			}

			Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
		}
	}

	[TestMethod]
	public void Decode_ScanOfUnknownComponent_IsRejected()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var broken = (byte[]) good.Clone();
		var sos = Array.FindIndex(broken, 2, b => b == 0xda) ;
		broken[sos + 4] = 9;
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	[TestMethod]
	public void Decode_ScanThatHasMoreComponentsThanTheFrame_IsRejected()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var broken = (byte[]) good.Clone();
		var sos = Array.FindIndex(broken, 2, b => b == 0xda);
		broken[sos + 3] = 2;
		Assert.ThrowsExactly<NotSupportedException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	[TestMethod]
	public void Decode_MarkerInsideTheData_IsAnError()
	{
		var good = Jpeg(new Options(32, 32, [( 1, 1 )], Pattern));
		var broken = (byte[]) good.Clone();
		var sos = Array.FindIndex(broken, 2, b => b == 0xda);
		broken[sos + 10] = 0xff;
		broken[sos + 11] = 0xd9;
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	[TestMethod]
	public void Decode_BrokenHuffmanTable_IsRejected()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var broken = (byte[]) good.Clone();
		var dht = Array.FindIndex(broken, 2, b => b == 0xc4);
		// claims far more codes than the segment holds
		broken[dht + 3] = 0x00;
		broken[dht + 4] = 0x15;
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	[TestMethod]
	public void Decode_UndefinedCode_IsRejected()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var broken = (byte[]) good.Clone();
		var sos = Array.FindIndex(broken, 2, b => b == 0xda);
		// all ones is not a code of the DC table
		for ( var i = sos + 7; i < broken.Length - 2; i++ )
		{
			broken[i] = 0xff;
		}

		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	#region lossy DNG

	private static byte[] Opcode(uint id, params double[] coefficients) =>
		[.. BitConverter.GetBytes(id).Reverse(), 1, 3, 0, 0, 0, 0, 0, 1, ..Size(coefficients), ..Params(coefficients)];

	private static byte[] Size(double[] c) => BitConverter.GetBytes((uint) ( 36 + ( c.Length * 8 ) )).Reverse().ToArray();

	private static byte[] Params(double[] c)
	{
		var bytes = new List<byte>();
		foreach ( var v in new uint[] { 0, 0, 8, 8, 0, 1, 1, 1, (uint) ( c.Length - 1 ) } )
		{
			bytes.AddRange(BitConverter.GetBytes(v).Reverse());
		}

		foreach ( var v in c )
		{
			bytes.AddRange(BitConverter.GetBytes(v).Reverse());
		}

		return bytes.ToArray();
	}

	private static byte[] OpcodeList(params byte[][] opcodes) =>
		[.. BitConverter.GetBytes((uint) opcodes.Length).Reverse(), .. opcodes.SelectMany(o => o)];

	private static byte[] LossyDng(byte[] jpeg, List<Entry>? extra = null, int samples = 3) =>
		DngVariantsTest.Dng(new DngVariantsTest.Layout(8, 8, samples, 8, 34892, Extra: extra), jpeg);

	private static byte[] ColourJpeg() =>
		Jpeg(new Options(8, 8, [( 1, 1 ), ( 1, 1 ), ( 1, 1 )], ( c, _, _ ) => c switch { 0 => 255, 1 => 128, _ => 0 },
			Adobe: 0));

	[TestMethod]
	public void LossyDng_WithoutOpcodes_UsesTheSrgbCurve()
	{
		var raw = RawDecoder.Decode(LossyDng(ColourJpeg()));
		Assert.IsTrue(raw.IsDemosaiced);
		Assert.AreEqual(65535, raw.WhiteLevel);
		Assert.AreEqual(65535, raw.Mosaic[0]);
		Assert.AreEqual(0, raw.Mosaic[2]);
		var expected = Math.Round(Math.Pow(( ( 128 / 255.0 ) + 0.055 ) / 1.055, 2.4) * 65535);
		Assert.AreEqual(expected, raw.Mosaic[1]);
	}

	[TestMethod]
	public void LossyDng_Polynomial_ReplacesTheCurveOfItsPlane()
	{
		// plane 1 only: value / 2 (coefficients 0 and 0.5)
		var list = OpcodeList(Opcode(9, 0, 1), Opcode(8, 0, 0.5));
		var raw = RawDecoder.Decode(LossyDng(ColourJpeg(),
			[SyntheticNef.Undefined(51009, list)]));
		// the opcode names planes 0 to 0 only, so the green plane keeps the sRGB curve
		Assert.AreEqual(32768, raw.Mosaic[0]);
	}

	[TestMethod]
	public void LossyDng_DamagedOpcodeLists_AreIgnored()
	{
		foreach ( var list in new[]
				 {
					 new byte[] { 0, 0 },
					 OpcodeList(Opcode(8, 0, 1))[..30],
					 [.. OpcodeList(Opcode(8, 0, 1))[..4], 0, 0, 0, 8, 0, 0, 0, 1, 0, 0, 0, 0, 0xff, 0xff, 0xff, 0xff],
					 OpcodeList(Opcode(8, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10))
				 } )
		{
			var raw = RawDecoder.Decode(LossyDng(ColourJpeg(), [SyntheticNef.Undefined(51009, list)]));
			Assert.AreEqual(65535, raw.Mosaic[0]);
		}
	}

	[TestMethod]
	public void LossyDng_JpegWithAnotherComponentCount_IsRejected()
	{
		var gray = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(LossyDng(gray)));
	}

	[TestMethod]
	public void LossyDng_Tiles_AreCopiedIntoPlace()
	{
		// a grey image in 8x8 tiles; the right and bottom tiles stick out of a 12x10 image
		var tile = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 200));
		var file = DngVariantsTest.Dng(
			new DngVariantsTest.Layout(12, 10, 1, 8, 34892, Tile: 8), tile, tile, tile, tile);
		var raw = RawDecoder.Decode(file);
		Assert.HasCount(12 * 10 * 3, raw.Mosaic);
		Assert.AreEqual(raw.Mosaic[0], raw.Mosaic[^1]);
	}

	[TestMethod]
	public void LossyDng_BlockOutsideTheFile_IsRejected()
	{
		var file = LossyDng(ColourJpeg());
		SyntheticTiff.PatchValue(file, 279, 1_000_000);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(file));
	}

	#endregion

	[TestMethod]
	public void Decode_BitsThatAreNoCode_AreRejected()
	{
		var good = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var sos = Array.FindIndex(good, 2, b => b == 0xda);
		var headerEnd = sos + 1 + ( ( good[sos + 1] << 8 ) | good[sos + 2] );
		var bytes = good[..headerEnd].ToList();
		for ( var i = 0; i < 16; i++ )
		{
			bytes.AddRange([0xff, 0x00]);
		}

		bytes.AddRange([0xff, 0xd9]);
		var broken = bytes.ToArray();
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	private static byte[] WithJunkBeforeRestarts(byte[] data)
	{
		var result = new List<byte>();
		for ( var i = 0; i < data.Length; i++ )
		{
			if ( data[i] == 0xff && i + 1 < data.Length && data[i + 1] is >= 0xd0 and <= 0xd7 )
			{
				result.AddRange([0x12, 0xff, 0x00, 0x34]);
			}

			result.Add(data[i]);
		}

		return result.ToArray();
	}

	[TestMethod]
	public void Gray_Restarts_SkipBytesThatDoNotBelongToTheData()
	{
		var o = new Options(80, 16, [( 1, 1 )], Pattern, Restart: 3);
		var data = Jpeg(o);
		var plain = BaselineJpegDecoder.Decode(data, 0, data.Length);
		var junk = WithJunkBeforeRestarts(data);
		var decoded = BaselineJpegDecoder.Decode(junk, 0, junk.Length);
		Assert.AreSequenceEqual(plain.Pixels, decoded.Pixels);
	}

	[TestMethod]
	public void Gray_WithoutTheRestartMarkers_IsRejected()
	{
		var data = Jpeg(new Options(80, 16, [( 1, 1 )], Pattern, Restart: 3));
		var stripped = new List<byte>();
		var sos = Array.FindIndex(data, 2, b => b == 0xda);
		for ( var i = 0; i < data.Length; i++ )
		{
			var isRestart = i > sos && data[i] == 0xff && i + 1 < data.Length &&
							data[i + 1] is >= 0xd0 and <= 0xd7;
			if ( isRestart )
			{
				i++;
				continue;
			}

			stripped.Add(data[i]);
		}

		var broken = stripped.ToArray();
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(broken, 0, broken.Length));
	}

	[TestMethod]
	public void Decode_WithoutTheAcTable_IsRejected()
	{
		var data = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var first = Array.FindIndex(data, 2, b => b == 0xc4);
		var second = Array.FindIndex(data, first + 1, b => b == 0xc4);
		data[second] = 0xfe;
		Assert.ThrowsExactly<InvalidDataException>(() => BaselineJpegDecoder.Decode(data, 0, data.Length));
	}

	[TestMethod]
	[DataRow(36, 4)]
	[DataRow(40, 0)]
	public void LossyDng_PolynomialForUnknownPlanes_IsIgnored(int field, int value)
	{
		var list = OpcodeList(Opcode(8, 0, 0.5));
		// the first opcode starts at byte 4, its parameters 16 bytes later
		BitConverter.GetBytes((uint) value).Reverse().ToArray().CopyTo(list, field);
		var raw = RawDecoder.Decode(LossyDng(ColourJpeg(), [SyntheticNef.Undefined(51009, list)]));
		Assert.AreEqual(65535, raw.Mosaic[0]);
	}

	[TestMethod]
	public void LossyDng_PolynomialOfTooHighADegree_IsIgnored()
	{
		var list = OpcodeList(Opcode(8, [0, 0.5, 0, 0, 0, 0, 0, 0, 0, 0]));
		var raw = RawDecoder.Decode(LossyDng(ColourJpeg(), [SyntheticNef.Undefined(51009, list)]));
		Assert.AreEqual(65535, raw.Mosaic[0]);
	}

	private static byte[] WithSegmentAfterTheStart(byte[] jpeg, int marker, byte[] body) =>
		[.. jpeg[..2], .. Segment(marker, body), .. jpeg[2..]];

	[TestMethod]
	[DataRow("Adob")]
	[DataRow("Bdobe_0123456")]
	[DataRow("Axobe_0123456")]
	public void Decode_App14ThatIsNoAdobeSegment_IsIgnored(string body)
	{
		var jpeg = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var data = WithSegmentAfterTheStart(jpeg, 0xee, System.Text.Encoding.ASCII.GetBytes(body));
		Assert.AreSequenceEqual(BaselineJpegDecoder.Decode(jpeg, 0, jpeg.Length).Pixels,
			BaselineJpegDecoder.Decode(data, 0, data.Length).Pixels);
	}

	[TestMethod]
	public void Decode_FrameHeaderThatIsTooShort_IsRejected()
	{
		var jpeg = Jpeg(new Options(8, 8, [( 1, 1 )], ( _, _, _ ) => 90));
		var data = WithSegmentAfterTheStart(jpeg, 0xc0, [8, 0, 8]);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			BaselineJpegDecoder.Decode(data, 0, data.Length));
	}

	[TestMethod]
	public void Decode_ScanBeforeTheFrame_IsRejected()
	{
		byte[] data = [0xff, 0xd8, .. Segment(0xda, [1, 1, 0, 0, 0x3f, 0]), 0, 0, 0xff, 0xd9];
		Assert.ThrowsExactly<NotSupportedException>(() =>
			BaselineJpegDecoder.Decode(data, 0, data.Length));
	}
}
