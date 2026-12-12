using System;
using System.IO;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>
///     ITU-T T.81 lossless JPEG (SOF3, Huffman) as used by DNG, CR2 and several other RAW formats.
///     Samples of all components are interleaved in the output (x * components + component).
/// </summary>
internal static class LosslessJpegDecoder
{
	internal sealed record Result(
		int FrameWidth,
		int Height,
		int Components,
		int Precision,
		ushort[] Samples);

	private sealed class HuffmanTable
	{
		private readonly int[] _maxCode = new int[18];
		private readonly int[] _minCode = new int[17];
		private readonly int[] _valPtr = new int[17];
		private readonly byte[] _values;

		public HuffmanTable(ReadOnlySpan<byte> counts, byte[] values)
		{
			_values = values;
			var k = 0;
			var code = 0;
			for ( var l = 1; l <= 16; l++ )
			{
				_valPtr[l] = k;
				_minCode[l] = code;
				code += counts[l - 1];
				k += counts[l - 1];
				_maxCode[l] = counts[l - 1] == 0 ? -1 : code - 1;
				code <<= 1;
			}

			_maxCode[17] = int.MaxValue;
		}

		public int ReadSymbol(ref BitReader br)
		{
			var code = br.Bit();
			var l = 1;
			while ( code > _maxCode[l] )
			{
				code = ( code << 1 ) | br.Bit();
				l++;
				if ( l > 16 )
				{
					throw new InvalidDataException("Bad Huffman code");
				}
			}

			var index = _valPtr[l] + code - _minCode[l];
			if ( index < 0 || index >= _values.Length )
			{
				throw new InvalidDataException("Bad Huffman index");
			}

			return _values[index];
		}
	}

	// Valid streams end within the last byte; anything more means truncated data
	private const int MaxPaddingBytes = 2;

	private struct BitReader(byte[] data, int pos, int end)
	{
		private int _cur;
		private int _count;
		public int Pos = pos;
		private int _overrun;

		public int Bit()
		{
			if ( _count == 0 )
			{
				_cur = NextByte();
				_count = 8;
			}

			_count--;
			return ( _cur >> _count ) & 1;
		}

		public int Bits(int n)
		{
			var v = 0;
			for ( var i = 0; i < n; i++ )
			{
				v = ( v << 1 ) | Bit();
			}

			return v;
		}

		private int NextByte()
		{
			if ( Pos >= end )
			{
				// Tolerate the final partial byte, but never decode zeros for truncated data
				if ( ++_overrun > MaxPaddingBytes )
				{
					throw new InvalidDataException("Unexpected end of JPEG data");
				}

				return 0;
			}

			var b = data[Pos];
			if ( b != 0xFF )
			{
				Pos++;
				return b;
			}

			if ( Pos + 1 < end && data[Pos + 1] == 0 )
			{
				Pos += 2;
				return 0xFF;
			}

			// A marker: do not consume, feed zero bits
			if ( ++_overrun > MaxPaddingBytes )
			{
				throw new InvalidDataException("Unexpected marker in JPEG data");
			}

			return 0;
		}

		/// <summary>Discard bit buffer and skip to just after the next RSTn marker</summary>
		public void Restart()
		{
			_count = 0;
			_overrun = 0;
			while ( Pos + 1 < end )
			{
				if ( data[Pos] == 0xFF && data[Pos + 1] >= 0xD0 && data[Pos + 1] <= 0xD7 )
				{
					Pos += 2;
					return;
				}

				Pos++;
			}

			throw new InvalidDataException("Missing restart marker");
		}
	}

	/// <summary>Everything the frame and scan headers say about how to decode the samples</summary>
	private sealed class Frame
	{
		public HuffmanTable?[] Tables { get; } = new HuffmanTable?[4];
		public int[] TableSelect { get; } = new int[4];
		public int Precision { get; set; }
		public int Height { get; set; }
		public int Width { get; set; }
		public int Components { get; set; }
		public int RestartInterval { get; set; }
		public int Predictor { get; set; }
		public int PointTransform { get; set; }
	}

	public static Result Decode(byte[] data, int offset, int length)
	{
		var end = offset + length;
		if ( offset < 0 || length < 4 || end > data.Length || data[offset] != 0xFF ||
			 data[offset + 1] != 0xD8 )
		{
			throw new InvalidDataException("Not a JPEG stream");
		}

		var frame = new Frame();
		var pos = offset + 2;
		while ( pos + 4 <= end )
		{
			if ( data[pos] != 0xFF || data[pos + 1] == 0xFF )
			{
				pos++;
				continue;
			}

			var marker = data[pos + 1];
			pos += 2;
			if ( marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7 )
			{
				continue;
			}

			if ( marker == 0xD9 )
			{
				break;
			}

			var segEnd = pos + ( ( data[pos] << 8 ) | data[pos + 1] );
			if ( segEnd < pos + 2 || segEnd > end )
			{
				throw new InvalidDataException("Bad JPEG segment length");
			}

			if ( ReadSegment(marker, data, pos, segEnd, frame) )
			{
				return DecodeScan(data, segEnd, end, frame);
			}

			pos = segEnd;
		}

		throw new InvalidDataException("No scan found in JPEG");
	}

	/// <summary>Applies one header segment; true when it was the scan header (start of data)</summary>
	private static bool ReadSegment(byte marker, byte[] data, int pos, int segEnd, Frame frame)
	{
		switch ( marker )
		{
			case 0xC4:
				ReadHuffmanTables(data, pos + 2, segEnd, frame.Tables);
				return false;
			case 0xC3:
				ReadFrameHeader(data, pos, frame);
				return false;
			case 0xDD:
				frame.RestartInterval = ( data[pos + 2] << 8 ) | data[pos + 3];
				return false;
			case 0xDA:
				ReadScanHeader(data, pos, frame);
				return true;
			default:
				if ( marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC) )
				{
					throw new NotSupportedException(
						$"JPEG process 0x{marker:X2} is not lossless (SOF3)");
				}

				return false;
		}
	}

	private static void ReadFrameHeader(byte[] data, int pos, Frame frame)
	{
		frame.Precision = data[pos + 2];
		frame.Height = ( data[pos + 3] << 8 ) | data[pos + 4];
		frame.Width = ( data[pos + 5] << 8 ) | data[pos + 6];
		frame.Components = data[pos + 7];
		if ( frame.Components is < 1 or > 4 || frame.Precision is < 2 or > 16 ||
			 frame.Width == 0 || frame.Height == 0 )
		{
			throw new InvalidDataException("Unsupported lossless JPEG frame");
		}

		for ( var i = 0; i < frame.Components; i++ )
		{
			if ( data[pos + 9 + ( i * 3 )] != 0x11 )
			{
				throw new NotSupportedException("Subsampled (YCbCr) lossless JPEG is not supported");
			}
		}
	}

	private static void ReadScanHeader(byte[] data, int pos, Frame frame)
	{
		if ( frame.Components == 0 )
		{
			throw new InvalidDataException("SOS before SOF");
		}

		var ns = data[pos + 2];
		if ( ns != frame.Components )
		{
			throw new NotSupportedException("Non-interleaved lossless JPEG");
		}

		for ( var i = 0; i < ns; i++ )
		{
			frame.TableSelect[i] = data[pos + 4 + ( i * 2 )] >> 4;
		}

		frame.Predictor = data[pos + 3 + ( ns * 2 )];
		frame.PointTransform = data[pos + 5 + ( ns * 2 )] & 0x0F;
	}

	private static void ReadHuffmanTables(byte[] data, int pos, int end, HuffmanTable?[] tables)
	{
		while ( pos + 17 <= end )
		{
			var tcth = data[pos];
			var th = tcth & 0x0F;
			if ( th > 3 )
			{
				throw new InvalidDataException("Bad Huffman table id");
			}

			var counts = data.AsSpan(pos + 1, 16);
			var total = 0;
			foreach ( var c in counts )
			{
				total += c;
			}

			if ( total > 256 || pos + 17 + total > end )
			{
				throw new InvalidDataException("Bad Huffman table size");
			}

			tables[th] = new HuffmanTable(counts, data.AsSpan(pos + 17, total).ToArray());
			pos += 17 + total;
		}
	}

	private static Result DecodeScan(byte[] data, int start, int end, Frame frame)
	{
		var width = frame.Width;
		var components = frame.Components;
		if ( (long) width * frame.Height * components > 1L << 30 )
		{
			throw new InvalidDataException("Implausible JPEG dimensions");
		}

		var samples = new ushort[width * frame.Height * components];
		var br = new BitReader(data, start, end);
		var rowStride = width * components;
		var initial = 1 << ( frame.Precision - frame.PointTransform - 1 );
		var segmentStart = 0;
		var total = width * frame.Height;

		for ( var m = 0; m < total; m++ )
		{
			if ( frame.RestartInterval > 0 && m > 0 && m % frame.RestartInterval == 0 )
			{
				br.Restart();
				segmentStart = m;
			}

			for ( var c = 0; c < components; c++ )
			{
				var table = frame.Tables[frame.TableSelect[c]] ??
							throw new InvalidDataException("Missing Huffman table");
				var diff = ReadDifference(table, ref br);
				var idx = ( m * components ) + c;
				var prediction = m == segmentStart
					? initial
					: Predict(samples, idx, m - segmentStart, m % width, components, rowStride,
						width, frame.Predictor);
				samples[idx] = (ushort) ( prediction + diff );
			}
		}

		if ( frame.PointTransform > 0 )
		{
			for ( var i = 0; i < samples.Length; i++ )
			{
				samples[i] <<= frame.PointTransform;
			}
		}

		return new Result(width, frame.Height, components, frame.Precision, samples);
	}

	private static int ReadDifference(HuffmanTable table, ref BitReader br)
	{
		var s = table.ReadSymbol(ref br);
		if ( s == 0 )
		{
			return 0;
		}

		if ( s == 16 )
		{
			return 32768;
		}

		var v = br.Bits(s);
		return v < 1 << ( s - 1 ) ? v - ( 1 << s ) + 1 : v;
	}

	/// <summary>
	///     The first row of a segment predicts from the left, the first column from above, the
	///     rest with the scan's predictor over the left (a), above (b) and above-left (c) samples.
	/// </summary>
	private static int Predict(ushort[] samples, int idx, int sinceSegmentStart, int x,
		int components, int rowStride, int width, int predictor)
	{
		if ( sinceSegmentStart < width )
		{
			return samples[idx - components];
		}

		if ( x == 0 )
		{
			return samples[idx - rowStride];
		}

		int ra = samples[idx - components];
		int rb = samples[idx - rowStride];
		int rc = samples[idx - rowStride - components];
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
}
