using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Codecs;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;
using global::starsky.foundation.rawdecode.Decoders;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Sony ARW1 (A100 to A390): fixed Huffman code, columns from right to left</summary>
[TestClass]
public sealed class Arw1Test
{
	// the code table of the format: (bits of the code, bits that follow it)
	private static readonly int[][] Codes =
	[
		[15, 17], [15, 16], [14, 15], [13, 14], [12, 13], [11, 12], [10, 11], [9, 10], [8, 9],
		[7, 8], [6, 7], [5, 6], [4, 5], [3, 4], [3, 3], [3, 0], [2, 2], [2, 1]
	];

	private sealed class BitWriter
	{
		private readonly List<byte> _bytes = [];
		private int _used;

		public void Put(uint value, int count)
		{
			for ( var i = count - 1; i >= 0; i-- )
			{
				if ( _used == 0 )
				{
					_bytes.Add(0);
				}

				if ( ( ( value >> i ) & 1 ) != 0 )
				{
					_bytes[^1] |= ( byte ) ( 0x80 >> _used );
				}

				_used = ( _used + 1 ) % 8;
			}
		}

		public byte[] ToArray() => _bytes.ToArray();
	}

	/// <summary>The code of a difference: its bit pattern and the length of the code itself</summary>
	private static void PutDifference(BitWriter writer, int diff)
	{
		var length = diff == 0 ? 0 : 32 - int.LeadingZeroCount(Math.Abs(diff));
		var bits = diff >= 0 ? ( uint ) diff : ( uint ) ( diff + ( 1 << length ) - 1 );
		var slot = 0;
		foreach ( var code in Codes )
		{
			if ( code[1] == length )
			{
				writer.Put(( uint ) ( slot >> ( 15 - code[0] ) ), code[0]);
				writer.Put(bits, length);
				return;
			}

			slot += 32768 >> code[0];
		}

		throw new ArgumentOutOfRangeException(nameof(diff));
	}

	/// <summary>Values in the order the camera wrote them</summary>
	private static byte[] Encode(ushort[] stored, int rawWidth, int rawHeight)
	{
		var writer = new BitWriter();
		var sum = 0;
		for ( var col = rawWidth - 1; col >= 0; col-- )
		{
			for ( var row = 0; row < rawHeight + 1; row += 2 )
			{
				if ( row == rawHeight )
				{
					row = 1;
				}

				PutDifference(writer, stored[( row * rawWidth ) + col] - sum);
				sum = stored[( row * rawWidth ) + col];
			}
		}

		return writer.ToArray();
	}

	private static ushort[] Values(int width, int height, int seed, int range = 4096)
	{
		var random = new Random(seed);
		var values = new ushort[width * height];
		for ( var i = 0; i < values.Length; i++ )
		{
			values[i] = ( ushort ) random.Next(range);
		}

		return values;
	}

	private static byte[] WithHeader(byte[] payload)
	{
		var data = new byte[16 + payload.Length];
		payload.CopyTo(data, 16);
		return data;
	}

	[TestMethod]
	[DataRow(4, 6, 4, 1)]
	[DataRow(9, 10, 10, 2)]
	[DataRow(31, 8, 6, 3)]
	public void Decode_ReturnsTheKeptRows(int width, int storedHeight, int height, int seed)
	{
		var stored = Values(width, storedHeight, seed);
		var mosaic = SonyArw1Decoder.Decode(WithHeader(Encode(stored, width, storedHeight)), 16,
			width, storedHeight, height);
		Assert.AreSequenceEqual(stored.AsSpan(0, width * height).ToArray(), mosaic);
	}

	[TestMethod]
	public void Decode_RepeatedValues_UseTheZeroLengthCode()
	{
		var stored = new ushort[8 * 4];
		Array.Fill(stored, ( ushort ) 100);
		var mosaic = SonyArw1Decoder.Decode(WithHeader(Encode(stored, 8, 4)), 16, 8, 4, 4);
		Assert.AreSequenceEqual(stored, mosaic);
	}

	[TestMethod]
	public void Decode_LargeSteps_UseTheLongestCodes()
	{
		// 12 bit data never needs more, but the format knows codes up to 15 bits of difference
		var stored = new ushort[4 * 2];
		for ( var i = 0; i < stored.Length; i++ )
		{
			stored[i] = ( ushort ) ( i % 2 == 0 ? 30000 : 3 );
		}

		var mosaic = SonyArw1Decoder.Decode(WithHeader(Encode(stored, 4, 2)), 16, 4, 2, 2);
		Assert.AreSequenceEqual(stored, mosaic);
	}

	[TestMethod]
	public void Decode_SixteenBitCode_IsMinusThirtyTwoK()
	{
		var writer = new BitWriter();
		// the 16 bit code: slot 1, 15 bits long
		writer.Put(1, 15);
		var data = WithHeader(writer.ToArray());
		var mosaic = SonyArw1Decoder.Decode(data, 16, 1, 2, 2);
		Assert.AreEqual(( ushort ) 0x8000, mosaic[0]);
	}

	[TestMethod]
	public void Decode_DataThatEndsEarly_Throws()
	{
		var stored = Values(64, 8, 4);
		var data = WithHeader(Encode(stored, 64, 8));
		Array.Resize(ref data, 40);
		Assert.ThrowsExactly<InvalidDataException>(() => SonyArw1Decoder.Decode(data, 16, 64, 8, 8));
	}

	[TestMethod]
	[DataRow(0, 8, 8, 8)]
	[DataRow(16, 0, 8, 8)]
	[DataRow(16, 8, 1, 1)]
	[DataRow(16, 8, 8, 0)]
	[DataRow(16, 8, 8, 9)]
	[DataRow(1000, 8, 8, 8)]
	public void Decode_ImplausibleLayout_Throws(int offset, int width, int storedHeight, int height)
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			SonyArw1Decoder.Decode(new byte[64], offset, width, storedHeight, height));
	}

	private static byte[] ArwFile(byte[] strip, int width, int height, string model = "DSLR-A330",
		uint? stripLength = null)
	{
		var tiff = new SyntheticTiff();
		var offset = tiff.Append(strip);
		var ifd = new List<Entry>
		{
			SyntheticNef.Long(256, (uint) width),
			SyntheticNef.Long(257, (uint) height),
			SyntheticNef.Short(258, 12),
			SyntheticNef.Short(259, 32767),
			SyntheticNef.Short(262, 32803),
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, model),
			SyntheticNef.Long(273, (uint) offset),
			SyntheticNef.Long(279, stripLength ?? (uint) strip.Length)
		};
		return tiff.Finish(tiff.WriteIfd(ifd));
	}

	[TestMethod]
	public void Decode_Arw1File_ReadsTheStoredImage()
	{
		const int width = 20;
		const int height = 12;
		var stored = Values(width, height + 8, 5);
		var strip = Encode(stored, width, height + 8);
		var raw = RawDecoder.Decode(ArwFile(strip, width, height));
		Assert.AreEqual(width, raw.Width);
		Assert.AreEqual(height, raw.Height);
		Assert.AreSequenceEqual(stored.AsSpan(0, width * height).ToArray(), raw.Mosaic);
		Assert.AreEqual(4095, raw.WhiteLevel);
	}

	[TestMethod]
	public void Decode_StripWithTheSizeOfRawPixels_IsNotArw1()
	{
		// as many bytes as pixels is ARW2, so it must not be read as ARW1
		var strip = new byte[20 * 12];
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(ArwFile(strip, 20, 12, stripLength: 20 * 12 + 1000)));
	}

	[TestMethod]
	public void Decode_A100_ReadsTheDataBehindTag330AndTheMrwWhiteBalance()
	{
		const int width = 3881;
		const int storedHeight = 2608;
		var tiff = new SyntheticTiff();
		// the MRW segments sit near the start of the file: PRD, then WBG (R, G, G, B)
		var segments = new List<byte>();
		segments.AddRange("\0PRD"u8.ToArray());
		segments.AddRange(BitConverter.GetBytes(24u));
		segments.AddRange(new byte[24]);
		segments.AddRange("\0WBG"u8.ToArray());
		segments.AddRange(BitConverter.GetBytes(12u));
		segments.AddRange([2, 2, 2, 2]);
		foreach ( var gain in new ushort[] { 500, 250, 250, 400 } )
		{
			segments.AddRange(BitConverter.GetBytes(gain));
		}

		tiff.Append(segments.ToArray());

		// every difference is zero: three bits of code per value, written as '011'
		var writer = new BitWriter();
		for ( var i = 0; i < width * storedHeight; i++ )
		{
			writer.Put(3, 3);
		}

		var offset = tiff.Append(writer.ToArray());
		var ifd = new List<Entry>
		{
			SyntheticNef.Long(256, 3872),
			SyntheticNef.Long(257, 2592),
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, "DSLR-A100"),
			SyntheticNef.Long(330, (uint) offset)
		};
		var raw = RawDecoder.Decode(tiff.Finish(tiff.WriteIfd(ifd)));
		Assert.AreEqual(width, raw.Width);
		Assert.AreEqual(storedHeight - 1, raw.Height);
		Assert.AreSequenceEqual(new byte[] { 1, 0, 2, 1 }, raw.CfaPattern);
		Assert.AreSequenceEqual(new[] { 0.5, 1, 0.625 }, raw.AsShotNeutral!);
		Assert.AreEqual(0, raw.Mosaic[100]);
	}

	[TestMethod]
	public void Decode_A100_WithoutMrwSegments_HasNoWhiteBalance()
	{
		var tiff = new SyntheticTiff();
		var writer = new BitWriter();
		for ( var i = 0; i < 3881 * 2608; i++ )
		{
			writer.Put(3, 3);
		}

		var offset = tiff.Append(writer.ToArray());
		var ifd = new List<Entry>
		{
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, "DSLR-A100"),
			SyntheticNef.Long(330, (uint) offset)
		};
		Assert.IsNull(RawDecoder.Decode(tiff.Finish(tiff.WriteIfd(ifd))).AsShotNeutral);
	}

	[TestMethod]
	public void Decode_A100_WithAnImpossibleSegmentLength_HasNoWhiteBalance()
	{
		var tiff = new SyntheticTiff();
		var segments = new List<byte>();
		segments.AddRange("\0PRD"u8.ToArray());
		segments.AddRange(BitConverter.GetBytes(0x7fffffffu));
		tiff.Append(segments.ToArray());
		var writer = new BitWriter();
		for ( var i = 0; i < 3881 * 2608; i++ )
		{
			writer.Put(3, 3);
		}

		var offset = tiff.Append(writer.ToArray());
		var ifd = new List<Entry>
		{
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, "DSLR-A100"),
			SyntheticNef.Long(330, (uint) offset)
		};
		Assert.IsNull(RawDecoder.Decode(tiff.Finish(tiff.WriteIfd(ifd))).AsShotNeutral);
	}

	[TestMethod]
	public void Decode_A100_WithoutAMake_IsCalledSony()
	{
		const int width = 3881;
		const int storedHeight = 2608;
		var tiff = new SyntheticTiff();
		var writer = new BitWriter();
		for ( var i = 0; i < width * storedHeight; i++ )
		{
			writer.Put(3, 3);
		}

		var offset = tiff.Append(writer.ToArray());
		var ifd = new List<Entry>
		{
			SyntheticNef.Long(256, 3872),
			SyntheticNef.Long(257, 2592),
			SyntheticNef.Ascii(272, "DSLR-A100"),
			SyntheticNef.Long(330, (uint) offset)
		};
		var raw = ArwDecoder.Decode(tiff.Finish(tiff.WriteIfd(ifd)));
		Assert.AreEqual("SONY", raw.Make);
	}

	[TestMethod]
	public void SonyArw1_OddRowCount_OnlyStoresTheEvenRows()
	{
		var data = new byte[128];
		var mosaic = SonyArw1Decoder.Decode(data, 16, 1, 3, 3);
		Assert.HasCount(3, mosaic);
	}
}
