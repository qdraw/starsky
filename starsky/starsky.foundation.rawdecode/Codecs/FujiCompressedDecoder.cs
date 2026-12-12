using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>
///     Fujifilm's lossless compressed X-Trans RAF data. The picture is cut into vertical blocks
///     of 768 columns that are coded independently. Inside a block every group of six sensor
///     rows becomes 17 "lines" (one per colour and row type); a sample is predicted from the
///     line above, then the difference is coded with an adaptive Golomb-like code whose
///     parameters depend on a quantised local gradient.
///     The format is documented by the LibRaw project (fuji_compressed.cpp, LGPL/CDDL), which
///     was used as the reference when writing this decoder. Lossy files and Bayer sensors with
///     this compression are not supported.
/// </summary>
internal static class FujiCompressedDecoder
{
	private const int Signature = 0x4953;
	private const int BlockWidth = 768;
	private const int MinValue = 0x40;

	// Line buffer indices
	private const int R2 = 2, R3 = 3, R4 = 4;
	private const int G2 = 5 + 2, G3 = 5 + 3, G4 = 5 + 4, G5 = 5 + 5, G6 = 5 + 6, G7 = 5 + 7;
	private const int B2 = 13 + 2, B3 = 13 + 3, B4 = 13 + 4;
	private const int LineCount = 18;

	internal readonly record struct Header(int Bits, int RawWidth, int RawHeight, int Blocks,
		int TotalLines, bool Lossless, int RawType);

	public static bool HasSignature(byte[] data, long offset) =>
		offset >= 0 && offset + 16 <= data.Length &&
		( ( data[offset] << 8 ) | data[offset + 1] ) == Signature;

	public static Header ReadHeader(byte[] data, long offset)
	{
		if ( !HasSignature(data, offset) )
		{
			throw new InvalidDataException("Not Fuji compressed data");
		}

		int U16(int o) => ( data[offset + o] << 8 ) | data[offset + o + 1];
		var header = new Header(data[offset + 4], U16(9), U16(5), data[offset + 13], U16(14),
			data[offset + 2] == 1, data[offset + 3]);
		var roundedWidth = U16(7);
		if ( U16(11) != BlockWidth || header.Blocks == 0 || header.RawHeight % 6 != 0 ||
			 header.RawHeight == 0 || header.TotalLines != header.RawHeight / 6 ||
			 header.Bits is not ( 12 or 14 or 16 ) || header.RawWidth <= 0 ||
			 header.RawWidth % 24 != 0 || roundedWidth != header.Blocks * BlockWidth ||
			 roundedWidth - header.RawWidth >= BlockWidth )
		{
			throw new InvalidDataException("Implausible Fuji compressed header");
		}

		return header;
	}

	/// <param name="xTransPattern">6x6 colours (0 red, 1 green, 2 blue) at the top-left of the frame</param>
	public static ushort[] Decode(byte[] data, long offset, long length, Header header,
		byte[] xTransPattern)
	{
		if ( header.RawType != 16 )
		{
			throw new NotSupportedException("Compressed Fuji Bayer files are not supported");
		}

		if ( !header.Lossless )
		{
			throw new NotSupportedException("Lossy compressed Fuji files are not supported");
		}

		if ( xTransPattern.Length != 36 )
		{
			throw new InvalidDataException("Compressed X-Trans data without a 6x6 layout");
		}

		var sizeTable = offset + 16;
		var tableBytes = ( long ) header.Blocks * 4;
		if ( sizeTable + tableBytes > data.Length )
		{
			throw new InvalidDataException("Fuji block table outside file");
		}

		var blockStart = new long[header.Blocks];
		var blockSize = new long[header.Blocks];
		var position = sizeTable + ( ( tableBytes + 0xf ) & ~0xfL );
		for ( var i = 0; i < header.Blocks; i++ )
		{
			var o = ( int ) ( sizeTable + ( i * 4 ) );
			blockSize[i] = ( ( long ) data[o] << 24 ) | ( ( long ) data[o + 1] << 16 ) |
						   ( ( long ) data[o + 2] << 8 ) | data[o + 3];
			blockStart[i] = position;
			position += blockSize[i];
			if ( position > data.Length || position > offset + length + 16 )
			{
				throw new InvalidDataException("Fuji block outside data");
			}
		}

		RawLimits.CheckImage(header.RawWidth, header.RawHeight, 1, data.Length);
		var mosaic = new ushort[( long ) header.RawWidth * header.RawHeight];
		try
		{
			Parallel.For(0, header.Blocks, block =>
				DecodeBlock(data, blockStart[block], blockSize[block], header, block, xTransPattern,
					mosaic));
		}
		catch ( AggregateException e ) when ( e.InnerException != null )
		{
			throw e.InnerException;
		}

		return mosaic;
	}

	private static void DecodeBlock(byte[] data, long start, long size, Header header, int block,
		byte[] pattern, ushort[] mosaic)
	{
		var state = new BlockState(header.Bits, BlockWidth * 2 / 3, new BitReader(data, start, size));
		var blockWidth = Math.Min(BlockWidth, header.RawWidth - ( BlockWidth * block ));
		for ( var line = 0; line < header.TotalLines; line++ )
		{
			RawDeadline.Check();
			state.DecodeGroup();
			state.CopyToMosaic(mosaic, header.RawWidth, block * BlockWidth, line * 6, blockWidth,
				pattern);
			state.Advance();
		}
	}

	private sealed class BitReader(byte[] data, long start, long size)
	{
		private readonly long _end = Math.Min(data.Length, start + size);
		private long _pos = start;
		private int _bit;
		private int _padding;

		private int CurrentByte()
		{
			if ( _pos < _end )
			{
				return data[_pos];
			}

			// Blocks may be rounded to 16 bytes; a few zero bytes past the end are harmless
			if ( ++_padding > 32 )
			{
				throw new InvalidDataException("Fuji data ended early");
			}

			return 0;
		}

		/// <summary>Counts zero bits up to and including the next one bit</summary>
		public int ZeroBits()
		{
			var count = 0;
			while ( true )
			{
				var b = ( CurrentByte() >> ( 7 - _bit ) ) & 1;
				Advance();
				if ( b == 1 )
				{
					return count;
				}

				count++;
				if ( count > 64 )
				{
					throw new InvalidDataException("Invalid Fuji code");
				}
			}
		}

		public int Read(int bits)
		{
			var value = 0;
			while ( bits > 0 )
			{
				var take = Math.Min(bits, 8 - _bit);
				var b = ( CurrentByte() >> ( 8 - _bit - take ) ) & ( ( 1 << take ) - 1 );
				value = ( value << take ) | b;
				bits -= take;
				_bit += take;
				if ( _bit == 8 )
				{
					_bit = 0;
					_pos++;
				}
			}

			return value;
		}

		private void Advance()
		{
			if ( ++_bit == 8 )
			{
				_bit = 0;
				_pos++;
			}
		}
	}

	internal static int BitDiff(int value1, int value2)
	{
		var bits = 0;
		while ( value2 < value1 && bits <= 14 )
		{
			bits++;
			if ( ( value2 << bits ) >= value1 )
			{
				break;
			}
		}

		return bits;
	}

	private sealed class BlockState
	{
		private readonly BitReader _reader;
		private readonly int _lineWidth;
		private readonly int _stride;
		private readonly ushort[] _lines;
		private readonly int _maxValue;
		private readonly int _totalValues;
		private readonly int _rawBits;
		private readonly int _maxBits;
		private readonly sbyte[] _quant;

		// Gradient statistics: [set 0..2][context 0..40] as (value1, value2)
		private readonly int[][] _evenA = NewGrads(), _oddA = NewGrads();

		public BlockState(int bits, int lineWidth, BitReader reader)
		{
			_reader = reader;
			_lineWidth = lineWidth;
			_stride = lineWidth + 2;
			_lines = new ushort[LineCount * _stride];
			_maxValue = ( 1 << bits ) - 1;
			_totalValues = _maxValue + 1;
			_rawBits = Log2Ceil(_totalValues);
			_maxBits = 4 * Log2Ceil(_maxValue + 1);
			_quant = BuildQuantTable(_maxValue);
			var start = Math.Max(2, ( _totalValues + 0x20 ) >> 6);
			foreach ( var grads in _evenA.Concat(_oddA) )
			{
				for ( var i = 0; i < grads.Length; i += 2 )
				{
					grads[i] = start;
					grads[i + 1] = 1;
				}
			}
		}

		// three tables of 41 (value1, value2) pairs, stored flat
		private static int[][] NewGrads() => [new int[41 * 2], new int[41 * 2], new int[41 * 2]];

		private static int Log2Ceil(int value)
		{
			var result = 0;
			if ( value-- != 0 )
			{
				do
				{
					result++;
				} while ( ( value >>= 1 ) != 0 );
			}

			return result;
		}

		/// <summary>Quantises a difference to -4..4 (lossless main table, base 0)</summary>
		private static sbyte[] BuildQuantTable(int maxValue)
		{
			// the header only allows 12, 14 and 16 bit, so the value range is always above these
			int[] thresholds = [0x12, 0x43, 0x114];
			var table = new sbyte[( 2 * maxValue ) + 1];
			for ( var v = -maxValue; v <= maxValue; v++ )
			{
				table[v + maxValue] = Quantize(v, thresholds);
			}

			return table;
		}

		private static sbyte Quantize(int value, int[] thresholds)
		{
			if ( value == 0 )
			{
				return 0;
			}

			var magnitude = Math.Abs(value);
			var level = 1 + thresholds.Count(t => magnitude >= t);
			return ( sbyte ) ( value < 0 ? -level : level );
		}

		private int At(int line, int pos) => ( line * _stride ) + 1 + pos;

		/// <summary>Reads one coded difference and updates the context statistics</summary>
		private int ReadCode(int[] grads, int context)
		{
			var zeros = _reader.ZeroBits();
			int code;
			if ( zeros < _maxBits - _rawBits - 1 )
			{
				var decBits = BitDiff(grads[context * 2], grads[( context * 2 ) + 1]);
				code = _reader.Read(decBits) + ( zeros << decBits );
			}
			else
			{
				code = _reader.Read(_rawBits) + 1;
			}

			if ( code >= _totalValues )
			{
				throw new InvalidDataException("Fuji code out of range");
			}

			code = ( code & 1 ) != 0 ? -1 - ( code / 2 ) : code / 2;
			grads[context * 2] += Math.Abs(code);
			if ( grads[( context * 2 ) + 1] == MinValue )
			{
				grads[context * 2] >>= 1;
				grads[( context * 2 ) + 1] >>= 1;
			}

			grads[( context * 2 ) + 1]++;
			return code;
		}

		private void Store(int index, int value)
		{
			if ( value < 0 )
			{
				value += _totalValues;
			}
			else if ( value > _maxValue )
			{
				value -= _totalValues;
			}

			_lines[index] = ( ushort ) Math.Clamp(value, 0, _maxValue);
		}

		/// <summary>Even positions are predicted from the previous lines only</summary>
		private void SampleEven(int line, int pos, int[] grads)
		{
			var i = At(line, pos);
			int rb = _lines[i - _stride], rc = _lines[i - _stride - 1], rd = _lines[i - _stride + 1],
				rf = _lines[i - ( 2 * _stride )];
			int diffCb = Math.Abs(rc - rb), diffFb = Math.Abs(rf - rb), diffDb = Math.Abs(rd - rb);
			var grad = ( 9 * _quant[_maxValue + rb - rf] ) + _quant[_maxValue + rc - rb];
			int interp;
			if ( diffCb > diffFb && diffCb > diffDb )
			{
				interp = rf + rd + ( 2 * rb );
			}
			else if ( diffDb > diffCb && diffDb > diffFb )
			{
				interp = rf + rc + ( 2 * rb );
			}
			else
			{
				interp = rd + rc + ( 2 * rb );
			}

			var code = ReadCode(grads, Math.Abs(grad));
			interp = ( interp >> 2 ) + ( grad < 0 ? -code : code );
			Store(i, interp);
		}

		/// <summary>Odd positions also use the already decoded left and right neighbours</summary>
		private void SampleOdd(int line, int pos, int[] grads)
		{
			var i = At(line, pos);
			int ra = _lines[i - 1], rb = _lines[i - _stride], rc = _lines[i - _stride - 1],
				rd = _lines[i - _stride + 1], rg = _lines[i + 1];
			var grad = ( 9 * _quant[_maxValue + rb - rc] ) + _quant[_maxValue + rc - ra];
			int interp;
			if ( ( rb > rc && rb > rd ) || ( rb < rc && rb < rd ) )
			{
				interp = ( rg + ra + ( 2 * rb ) ) >> 2;
			}
			else
			{
				interp = ( ra + rg ) >> 1;
			}

			var code = ReadCode(grads, Math.Abs(grad));
			interp += grad < 0 ? -code : code;
			Store(i, interp);
		}

		/// <summary>Positions the encoder skips are filled with the same prediction</summary>
		private void InterpEven(int line, int pos)
		{
			var i = At(line, pos);
			int rb = _lines[i - _stride], rc = _lines[i - _stride - 1], rd = _lines[i - _stride + 1],
				rf = _lines[i - ( 2 * _stride )];
			int diffCb = Math.Abs(rc - rb), diffFb = Math.Abs(rf - rb), diffDb = Math.Abs(rd - rb);
			if ( diffCb > diffFb && diffCb > diffDb )
			{
				_lines[i] = ( ushort ) ( ( rf + rd + ( 2 * rb ) ) >> 2 );
			}
			else if ( diffDb > diffCb && diffDb > diffFb )
			{
				_lines[i] = ( ushort ) ( ( rf + rc + ( 2 * rb ) ) >> 2 );
			}
			else
			{
				_lines[i] = ( ushort ) ( ( rd + rc + ( 2 * rb ) ) >> 2 );
			}
		}

		private void Extend(int first, int last)
		{
			for ( var l = first; l <= last; l++ )
			{
				_lines[l * _stride] = _lines[( ( l - 1 ) * _stride ) + 1];
				_lines[( l * _stride ) + _lineWidth + 1] = _lines[( ( l - 1 ) * _stride ) + _lineWidth];
			}
		}

		private void ExtendRed() => Extend(R2, R4);
		private void ExtendGreen() => Extend(G2, G7);
		private void ExtendBlue() => Extend(B2, B4);

		/// <summary>
		///     One pass walks the even and odd positions of two lines together; the even step
		///     is specific to each pass while the odd step always codes both lines.
		/// </summary>
		private void RunPass(int first, int second, int set, Action<int> even)
		{
			var w = _lineWidth;
			int e = 0, o = 1;
			while ( e < w || o < w )
			{
				if ( e < w )
				{
					even(e);
					e += 2;
				}

				if ( e > 8 )
				{
					SampleOdd(first, o, _oddA[set]);
					SampleOdd(second, o, _oddA[set]);
					o += 2;
				}
			}
		}

		private void SampleOrInterp(int line, int pos, int set, bool interpolate)
		{
			if ( interpolate )
			{
				InterpEven(line, pos);
			}
			else
			{
				SampleEven(line, pos, _evenA[set]);
			}
		}

		public void DecodeGroup()
		{
			// The order of the passes mirrors the order of the bit stream, which interleaves
			// the colours of consecutive rows.

			// 1: R2 interpolated / G2 coded
			RunPass(R2, G2, 0, e =>
			{
				InterpEven(R2, e);
				SampleEven(G2, e, _evenA[0]);
			});
			ExtendRed();
			ExtendGreen();

			// 2: G3 coded / B2 interpolated
			RunPass(G3, B2, 1, e =>
			{
				SampleEven(G3, e, _evenA[1]);
				InterpEven(B2, e);
			});
			ExtendGreen();
			ExtendBlue();

			// 3: R3 partly coded / G4 interpolated
			RunPass(R3, G4, 2, e =>
			{
				SampleOrInterp(R3, e, 2, ( e & 3 ) == 0);
				InterpEven(G4, e);
			});
			ExtendRed();
			ExtendGreen();

			// 4: G5 coded / B3 partly coded
			RunPass(G5, B3, 0, e =>
			{
				SampleEven(G5, e, _evenA[0]);
				SampleOrInterp(B3, e, 0, ( e & 3 ) == 2);
			});
			ExtendGreen();
			ExtendBlue();

			// 5: R4 partly coded / G6 coded
			RunPass(R4, G6, 1, e =>
			{
				SampleOrInterp(R4, e, 1, ( e & 3 ) == 2);
				SampleEven(G6, e, _evenA[1]);
			});
			ExtendRed();
			ExtendGreen();

			// 6: G7 interpolated / B4 partly coded
			RunPass(G7, B4, 2, e =>
			{
				InterpEven(G7, e);
				SampleOrInterp(B4, e, 2, ( e & 3 ) == 0);
			});
			ExtendGreen();
			ExtendBlue();
		}

		public void CopyToMosaic(ushort[] mosaic, int rawWidth, int left, int top, int width,
			byte[] pattern)
		{
			for ( var row = 0; row < 6; row++ )
			{
				var rowStart = ( ( long ) ( top + row ) * rawWidth ) + left;
				for ( var x = 0; x < width; x++ )
				{
					var line = pattern[( row * 6 ) + ( x % 6 )] switch
					{
						0 => R2 + ( row >> 1 ),
						2 => B2 + ( row >> 1 ),
						_ => G2 + row
					};
					// Samples of a colour are stored without gaps, 2 of every 3 columns
					var index = ( ( ( x * 2 / 3 ) & 0x7FFFFFFE ) | ( ( x % 3 ) & 1 ) ) + ( ( x % 3 ) >> 1 );
					mosaic[rowStart + x] = _lines[At(line, index)];
				}
			}
		}

		/// <summary>Keeps the last two lines of each colour as context for the next group</summary>
		public void Advance()
		{
			void Copy(int to, int from) =>
				Array.Copy(_lines, from * _stride, _lines, to * _stride, _stride);

			Copy(0, 3);
			Copy(1, 4);
			Copy(5, 11);
			Copy(6, 12);
			Copy(13, 16);
			Copy(14, 17);
			foreach ( var (first, count) in new[] { (R2, 3), (G2, 6), (B2, 3) } )
			{
				Array.Clear(_lines, first * _stride, count * _stride);
				_lines[first * _stride] = _lines[( ( first - 1 ) * _stride ) + 1];
				_lines[( first * _stride ) + _lineWidth + 1] =
					_lines[( ( first - 1 ) * _stride ) + _lineWidth];
			}
		}
	}
}
