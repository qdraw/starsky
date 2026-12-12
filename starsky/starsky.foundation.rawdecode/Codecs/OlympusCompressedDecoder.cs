using System;
using System.IO;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>
///     Olympus (and OM System) "ORF" compression for 12 and 14 bit data. The stream is a
///     variable length code of the difference to a predictor taken from the pixels two rows and
///     two columns away (the same colour in a Bayer pattern). The coding constants are not fixed:
///     the camera stores them in the ImageProcessing block of the MakerNote (tags 0x640-0x653).
/// </summary>
internal static class OlympusCompressedDecoder
{
	/// <summary>Values of ImageProcessing tags 0x640 to 0x653, in that order</summary>
	internal sealed class Parameters
	{
		public int T640 { get; init; }
		public int T641 { get; init; }
		public int T642 { get; init; }
		public int T643 { get; init; }
		public int T644 { get; init; }
		public int T645 { get; init; }
		public int T646 { get; init; }
		public int T647 { get; init; }
		public int T648 { get; init; }
		public int T649 { get; init; }
		public int T650 { get; init; }
		public int T651 { get; init; }
		public int T652 { get; init; }
		public int T653 { get; init; }
	}

	public static ushort[] Decode(byte[] data, int offset, int length, int width, int height,
		Parameters p)
	{
		Validate(p);
		var end = Math.Min(data.Length, offset + ( long ) length);
		var pump = new BitPump(data, offset, ( int ) end);
		ReadHeader(pump, p.T653);

		var state = new PixelState(p, pump, width, new ushort[width * height]);
		for ( var row = 0; row < height; row++ )
		{
			RawDeadline.Check();
			for ( var col = 0; col < width; col++ )
			{
				state.DecodePixel(row, col);
			}
		}

		return state.Mosaic;
	}

	/// <summary>A short marker: 'T653' bytes with value 1 followed by two zero bytes</summary>
	private static void ReadHeader(BitPump pump, int markerLength)
	{
		ulong marker = 0;
		for ( var i = 0; i < markerLength; i++ )
		{
			marker = ( marker << 8 ) | ( uint ) pump.NextByte();
		}

		var padding1 = pump.NextByte();
		var padding2 = pump.NextByte();
		if ( marker != 1 || ( padding1 | padding2 ) != 0 )
		{
			throw new InvalidDataException("Olympus compressed stream has no valid header");
		}
	}

	/// <summary>Predictor state that runs from pixel to pixel</summary>
	private sealed class PixelState
	{
		private readonly int[] _bitCounts = BuildBitCounts();
		private readonly int[] _context = new int[4];
		private readonly int _maxBits;
		private readonly int _oneShl641;
		private readonly int _oneShl645;
		private readonly Parameters _p;
		private readonly BitPump _pump;
		private readonly int _width;
		private int _gcode;
		private int _glc;
		private int _lastPrediction;
		private int _previousCode;

		public PixelState(Parameters p, BitPump pump, int width, ushort[] mosaic)
		{
			_p = p;
			_pump = pump;
			_width = width;
			Mosaic = mosaic;
			_maxBits = Math.Max(1, p.T652);
			_oneShl641 = 1 << p.T641;
			_oneShl645 = 1 << ( p.T645 & 0x1f );
		}

		public ushort[] Mosaic { get; }

		private static int[] BuildBitCounts()
		{
			var counts = new int[65536];
			for ( int i = 0, n = 1; i < 16; i++ )
			{
				for ( var j = 0; j < 1 << i; j++ )
				{
					counts[n++] = i + 1;
				}
			}

			return counts;
		}

		public void DecodePixel(int row, int col)
		{
			var previous = _gcode;
			_gcode = _glc;
			var psel = col > 1 && _oneShl645 >= previous ? _context[3] + 1 : 0;
			_context[3] = _context[2];
			_context[2] = psel;
			var wbits = BitsToRead(previous, psel, col);

			var code = _pump.ReadCode(wbits, _p.T640, _p.T643, _maxBits, out _glc, out var low640,
				out var low643);
			code = ExpandCode(code, low643, col, out var vbits);

			_previousCode = _context[0];
			_context[0] = _p.T644 == 15 ? 0 : vbits >> _p.T644;
			var west = col < 2 ? _p.T642 : _context[1];
			var north = row < 2 ? _p.T642 : Mosaic[( ( row - 2 ) * _width ) + col] >> _p.T640;
			var northWest = row < 2 || col < 2
				? _p.T642
				: Mosaic[( ( row - 2 ) * _width ) + col - 2] >> _p.T640;
			_context[1] = _lastPrediction;
			north = Predict(west, north, northWest, _oneShl641);
			_lastPrediction = code + north;
			Mosaic[( row * _width ) + col] = ( ushort ) ( low640 + ( ( code + north ) << _p.T640 ) );
		}

		private int BitsToRead(int previous, int psel, int col)
		{
			int wbits;
			if ( col > 1 )
			{
				var highBitCount = _bitCounts[previous & 0xffff];
				var t1 = psel >= _p.T646 ? _p.T648 : _p.T650;
				var t2 = psel >= _p.T646 ? _p.T647 : _p.T649;
				wbits = t2 + Math.Max(highBitCount - t1, -1) + 1;
			}
			else
			{
				wbits = _p.T649;
			}

			wbits = Math.Min(wbits, _p.T651);
			if ( wbits is >= 16 or < 0 )
			{
				throw new InvalidDataException("Corrupt Olympus compressed stream");
			}

			return wbits;
		}

		/// <summary>Merges the low bits and adds the running prediction of the code</summary>
		private int ExpandCode(int code, int low643, int col, out int vbits)
		{
			if ( _p.T643 == 0 )
			{
				vbits = 0;
				return code;
			}

			var v = col < 2 ? 0 : _previousCode;
			if ( _p.T643 == 1 )
			{
				code = low643 + ( 2 * ( v + code ) );
				vbits = v + ( code >> 1 );
				return code;
			}

			code = low643 + ( 4 * ( v + code ) );
			vbits = ( ( code >> 1 ) & unchecked(( int ) 0xFFFFFFFE) ) + v + ( code >> 2 );
			return code;
		}

		private static int Predict(int west, int north, int northWest, int limit)
		{
			if ( west >= north && northWest >= west )
			{
				return north;
			}

			if ( northWest <= north && west >= north )
			{
				return west;
			}

			if ( northWest < north || west >= north )
			{
				if ( northWest > west || west >= north )
				{
					if ( Math.Abs(north - northWest) > limit )
					{
						return north + west - northWest;
					}

					if ( Math.Abs(west - northWest) <= limit )
					{
						return ( north + west ) >> 1;
					}

					return north + west - northWest;
				}

				return north;
			}

			return west;
		}
	}

	private static void Validate(Parameters p)
	{
		if ( p.T640 is < 0 or > 12 || p.T641 is < 0 or > 30 || p.T643 is < 0 or > 2 ||
			 p.T644 is < 0 or > 15 || p.T645 is < 0 or > 30 || p.T651 is < 0 or > 15 ||
			 p.T652 < 0 || p.T653 is < 1 or > 8 || p.T646 < 0 )
		{
			throw new NotSupportedException("Olympus compression parameters out of range");
		}
	}

	/// <summary>Bit reader that keeps up to 32 bits and refills 16 bits at a time</summary>
	private sealed class BitPump(byte[] data, int start, int end)
	{
		private uint _bitCount;
		private uint _bitStorage;
		private int _pos = start;

		public int NextByte() => _pos < end ? data[_pos++] : 0;

		private uint Get2() => ( uint ) ( ( NextByte() << 8 ) | NextByte() );

		private uint Get4() => ( Get2() << 16 ) | Get2();

		private void ReplaceData()
		{
			_bitStorage = Get4();
			_bitCount = 32;
		}

		private uint AddData()
		{
			_bitStorage = ( _bitStorage << 16 ) | Get2();
			_bitCount += 16;
			return _bitCount;
		}

		private void SkipBit(ref uint vbits)
		{
			if ( vbits == 0 )
			{
				ReplaceData();
				vbits = --_bitCount;
			}
			else
			{
				_bitCount = --vbits;
			}
		}

		private uint GetBits(int n)
		{
			while ( _bitCount < n )
			{
				AddData();
			}

			var result = ( _bitStorage << ( int ) ( 32 - ( _bitCount & 0x1f ) ) ) >> ( 32 - n );
			_bitCount -= ( uint ) n;
			return result;
		}

		/// <summary>After a long run of zero bits the high part is stored verbatim</summary>
		private uint ReadEscape(int wbits, ref uint vbits)
		{
			uint high = 0;
			if ( wbits != 15 )
			{
				var i = ( uint ) ( 15 - wbits );
				while ( vbits < i )
				{
					vbits = AddData();
				}

				high = ( _bitStorage << ( int ) ( 32 - ( vbits & 0x1f ) ) ) >> ( wbits + 17 );
				vbits -= i;
				_bitCount = vbits;
			}

			SkipBit(ref vbits);
			return high;
		}

		/// <summary>Reads one prefix coded value; <paramref name="glc" /> is the unsigned magnitude</summary>
		public int ReadCode(int wbits, int t640, int t643, int t652, out int glc, out int low640,
			out int low643)
		{
			if ( _bitCount == 0 )
			{
				ReplaceData();
			}

			var v = --_bitCount;
			var highDataBit = ( _bitStorage >> ( int ) v ) & 1;
			low643 = t643 != 0 ? ( int ) GetBits(t643) : 0;
			low640 = t640 != 0 ? ( int ) GetBits(t640) : 0;

			var vbits = _bitCount;
			uint high = 0;
			while ( true )
			{
				SkipBit(ref vbits);
				if ( ( ( _bitStorage >> ( int ) vbits ) & 1 ) != 0 )
				{
					break;
				}

				if ( ( uint ) t652 == ++high )
				{
					high = ReadEscape(wbits, ref vbits);
					break;
				}
			}

			uint low = 0;
			if ( wbits >= 1 )
			{
				while ( vbits < wbits )
				{
					vbits = AddData();
				}

				low = ( _bitStorage << ( int ) ( 32 - ( vbits & 0x1f ) ) ) >> ( 32 - ( wbits & 0x1f ) );
				_bitCount = vbits - ( uint ) wbits;
			}

			glc = ( int ) ( low | ( high << wbits ) );
			return glc ^ -( int ) highDataBit;
		}
	}
}
