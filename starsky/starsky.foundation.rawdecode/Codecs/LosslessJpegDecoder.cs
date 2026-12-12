using System;
using System.IO;
using System.Linq;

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
		ushort[] Samples,
		int Subsampling = 0);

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

		/// <summary>
		///     Canon sRAW and mRAW: Y at twice the resolution of Cb and Cr, 1 for two Y samples
		///     per MCU and 3 for four. Zero for ordinary frames.
		/// </summary>
		public int Subsampling { get; set; }
	}

	public static Result Decode(byte[] data, int offset, int length)
	{
		var end = offset + length;
		EnsureJpegStart(data, offset, length);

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
			if ( marker == 0xD9 )
			{
				break;
			}

			if ( marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7 )
			{
				continue;
			}

			var segEnd = SegmentEnd(data, pos, end);
			if ( ReadSegment(marker, data, pos, segEnd, frame) )
			{
				return DecodeScan(data, segEnd, end, frame);
			}

			pos = segEnd;
		}

		throw new InvalidDataException("No scan found in JPEG");
	}

	private static void EnsureJpegStart(byte[] data, int offset, int length)
	{
		if ( offset < 0 || length < 4 || offset + length > data.Length || data[offset] != 0xFF ||
			 data[offset + 1] != 0xD8 )
		{
			throw new InvalidDataException("Not a JPEG stream");
		}
	}

	private static int SegmentEnd(byte[] data, int pos, int end)
	{
		var segEnd = pos + ( ( data[pos] << 8 ) | data[pos + 1] );
		return segEnd < pos + 2 || segEnd > end
			? throw new InvalidDataException("Bad JPEG segment length")
			: segEnd;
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
				if ( ( marker & 0xF0 ) == 0xC0 && marker is not ( 0xC8 or 0xCC ) )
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

		var sampling = new int[frame.Components];
		for ( var i = 0; i < frame.Components; i++ )
		{
			sampling[i] = data[pos + 9 + ( i * 3 )];
		}

		if ( sampling.All(x => x == 0x11) )
		{
			return;
		}

		// the layouts Canon uses: luma 2x1 or 2x2, both chroma components 1x1
		if ( frame.Components != 3 || sampling[0] is not ( 0x21 or 0x22 ) || sampling[1] != 0x11 ||
			 sampling[2] != 0x11 || frame.Width % 2 != 0 )
		{
			throw new NotSupportedException("This subsampling of lossless JPEG is not supported");
		}

		frame.Subsampling = ( ( sampling[0] >> 4 ) * ( sampling[0] & 15 ) ) - 1;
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
			var select = data[pos + 4 + ( i * 2 )] >> 4;
			if ( select > 3 )
			{
				throw new InvalidDataException("Bad Huffman table selector");
			}

			frame.TableSelect[i] = select;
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

	/// <summary>
	///     Canon sRAW: a unit of the scan is two columns, carrying the luma samples of all their
	///     pixels followed by one Cb and one Cr. A luma sample is predicted from the luma sample
	///     before it, a chroma sample from the same one of the unit before, and the first unit of
	///     a row from the first unit of the row above.
	/// </summary>
	private static Result DecodeSubsampled(byte[] data, int start, int end, Frame frame)
	{
		if ( frame.Predictor != 1 )
		{
			throw new NotSupportedException("Subsampled lossless JPEG with a predictor other than 1");
		}

		var clrs = 3 + frame.Subsampling;
		var units = frame.Width / 2;
		var luma = ( clrs >> 1 ) - 1;
		var rows = ( frame.Height + luma - 1 ) / luma;
		RawLimits.CheckImage(units, rows, clrs, data.Length);

		var scan = new SubsampledScan(frame, units, rows * units * clrs, clrs);
		var br = new BitReader(data, start, end);
		for ( var unit = 0; unit < units * rows; unit++ )
		{
			if ( ( unit & 0xFFF ) == 0 )
			{
				RawDeadline.Check();
			}

			if ( frame.RestartInterval > 0 && unit > 0 && unit % frame.RestartInterval == 0 )
			{
				br.Restart();
				scan.ResetRowStart();
			}

			scan.ReadUnit(ref br, unit);
		}

		ShiftPointTransform(scan.Samples, frame.PointTransform);
		return new Result(units, rows, clrs, frame.Precision, scan.Samples, frame.Subsampling);
	}

	/// <summary>The running state of an sRAW scan</summary>
	private sealed class SubsampledScan
	{
		private readonly HuffmanTable _lumaTable;
		private readonly HuffmanTable _chromaTable;
		private readonly int _sraw;
		private readonly int _units;
		private readonly int _clrs;
		private readonly int _initial;
		private readonly int[] _firstOfRow;
		private int _previousLuma;

		public SubsampledScan(Frame frame, int units, int sampleCount, int clrs)
		{
			_lumaTable = frame.Tables[frame.TableSelect[0]] ??
						 throw new InvalidDataException("Missing Huffman table");
			_chromaTable = frame.Tables[frame.TableSelect[1]] ??
						   throw new InvalidDataException("Missing Huffman table");
			_sraw = frame.Subsampling;
			_units = units;
			_clrs = clrs;
			_initial = 1 << ( frame.Precision - frame.PointTransform - 1 );
			_firstOfRow = new int[clrs];
			Samples = new ushort[sampleCount];
			ResetRowStart();
		}

		public ushort[] Samples { get; }

		public void ResetRowStart() => Array.Fill(_firstOfRow, _initial);

		public void ReadUnit(ref BitReader br, int unit)
		{
			var column = unit % _units;
			for ( var c = 0; c < _clrs; c++ )
			{
				var isLuma = c <= _sraw;
				var diff = ReadDifference(isLuma ? _lumaTable : _chromaTable, ref br);
				var index = ( unit * _clrs ) + c;
				var value = Prediction(index, column, c, isLuma) + diff;
				Samples[index] = ( ushort ) value;
				if ( isLuma )
				{
					_previousLuma = value;
				}

				if ( column == 0 && ( c == 0 || !isLuma ) )
				{
					_firstOfRow[c] = value;
				}
			}
		}

		private int Prediction(int index, int column, int c, bool isLuma)
		{
			if ( isLuma && ( column | c ) != 0 )
			{
				return _previousLuma;
			}

			return column != 0 ? Samples[index - _clrs] : _firstOfRow[c];
		}
	}

	private static void ShiftPointTransform(ushort[] samples, int pointTransform)
	{
		if ( pointTransform == 0 )
		{
			return;
		}

		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] <<= pointTransform;
		}
	}

	private static Result DecodeScan(byte[] data, int start, int end, Frame frame)
	{
		if ( frame.Subsampling > 0 )
		{
			return DecodeSubsampled(data, start, end, frame);
		}

		var width = frame.Width;
		var components = frame.Components;
		RawLimits.CheckImage(width, frame.Height, components, data.Length);

		var samples = new ushort[width * frame.Height * components];
		var br = new BitReader(data, start, end);
		var rowStride = width * components;
		var initial = 1 << ( frame.Precision - frame.PointTransform - 1 );
		var segmentStart = 0;
		var total = width * frame.Height;

		for ( var m = 0; m < total; m++ )
		{
			if ( ( m & 0xFFF ) == 0 )
			{
				RawDeadline.Check();
			}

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
						frame.Predictor);
				samples[idx] = ( ushort ) ( prediction + diff );
			}
		}

		ShiftPointTransform(samples, frame.PointTransform);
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
		int components, int rowStride, int predictor)
	{
		if ( sinceSegmentStart < rowStride / components )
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
