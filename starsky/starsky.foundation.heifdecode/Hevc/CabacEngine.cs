using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     The arithmetic decoding engine of H.265 9.3.4.3, written the way the specification
///     describes it (a 9 bit offset register that is refilled one bit at a time). That keeps
///     <see cref="BitPosition" /> exact, which the end of slice segments and wavefront substreams
///     need; a faster byte wise engine can replace it behind the same members.
/// </summary>
internal sealed class CabacEngine
{
	// Table 9-52 (rangeTabLps), 64 states x 4 values of (range >> 6) & 3
	private static readonly byte[] RangeTabLps =
	[
		128, 176, 208, 240, 128, 167, 197, 227, 128, 158, 187, 216, 123, 150, 178, 205,
		116, 142, 169, 195, 111, 135, 160, 185, 105, 128, 152, 175, 100, 122, 144, 166,
		95, 116, 137, 158, 90, 110, 130, 150, 85, 104, 123, 142, 81, 99, 117, 135,
		77, 94, 111, 128, 73, 89, 105, 122, 69, 85, 100, 116, 66, 80, 95, 110,
		62, 76, 90, 104, 59, 72, 86, 99, 56, 69, 81, 94, 53, 65, 77, 89,
		51, 62, 73, 85, 48, 59, 69, 80, 46, 56, 66, 76, 43, 53, 63, 72,
		41, 50, 59, 69, 39, 48, 56, 65, 37, 45, 54, 62, 35, 43, 51, 59,
		33, 41, 48, 56, 32, 39, 46, 53, 30, 37, 43, 50, 29, 35, 41, 48,
		27, 33, 39, 45, 26, 31, 37, 43, 24, 30, 35, 41, 23, 28, 33, 39,
		22, 27, 32, 37, 21, 26, 30, 35, 20, 24, 29, 33, 19, 23, 27, 31,
		18, 22, 26, 30, 17, 21, 25, 28, 16, 20, 23, 27, 15, 19, 22, 25,
		14, 18, 21, 24, 14, 17, 20, 23, 13, 16, 19, 22, 12, 15, 18, 21,
		12, 14, 17, 20, 11, 14, 16, 19, 11, 13, 15, 18, 10, 12, 15, 17,
		10, 12, 14, 16, 9, 11, 13, 15, 9, 11, 12, 14, 8, 10, 12, 14,
		8, 9, 11, 13, 7, 9, 11, 12, 7, 9, 10, 12, 7, 8, 10, 11,
		6, 8, 9, 11, 6, 7, 9, 10, 6, 7, 8, 9, 2, 2, 2, 2
	];

	// Table 9-53
	private static readonly byte[] TransIdxLps =
	[
		0, 0, 1, 2, 2, 4, 4, 5, 6, 7, 8, 9, 9, 11, 11, 12, 13, 13, 15, 15, 16, 16, 18, 18, 19, 19,
		21, 21, 22, 22, 23, 24, 24, 25, 26, 26, 27, 27, 28, 29, 29, 30, 30, 30, 31, 32, 32, 33, 33,
		33, 34, 34, 35, 35, 35, 36, 36, 36, 37, 37, 37, 38, 38, 63
	];

	private readonly byte[] _data;
	private readonly long _endBit;
	private long _bit;
	private int _range;
	private int _offset;

	/// <param name="data">RBSP bytes of the slice segment (emulation prevention removed)</param>
	public CabacEngine(byte[] data, int startByte)
	{
		_data = data;
		_endBit = ( long ) data.Length * 8;
		Initialize(startByte);
	}

	/// <summary>Bits consumed so far; after a terminating bin of 1 the last of them is the stop bit</summary>
	public long BitPosition => _bit;

	/// <summary>9.3.2.5, also used at the start of every wavefront substream and tile</summary>
	public void Initialize(int startByte)
	{
		_bit = ( long ) startByte * 8;
		_range = 510;
		_offset = 0;
		for ( var i = 0; i < 9; i++ )
		{
			_offset = ( _offset << 1 ) | ReadBit();
		}
	}

	private int ReadBit()
	{
		if ( _bit >= _endBit )
		{
			throw new InvalidDataException("Slice data ended inside the arithmetic code");
		}

		var value = ( _data[_bit >> 3] >> ( 7 - ( int ) ( _bit & 7 ) ) ) & 1;
		_bit++;
		return value;
	}

	/// <summary>Context coded bin; <paramref name="states" /> holds (pStateIdx &lt;&lt; 1) | valMps per context</summary>
	public int DecodeBin(byte[] states, int ctxIdx)
	{
		var state = states[ctxIdx];
		var pState = state >> 1;
		var mps = state & 1;
		var lps = RangeTabLps[( pState << 2 ) | ( ( _range >> 6 ) & 3 )];
		_range -= lps;
		int bin;
		if ( _offset >= _range )
		{
			bin = 1 - mps;
			_offset -= _range;
			_range = lps;
			if ( pState == 0 )
			{
				mps = 1 - mps;
			}

			pState = TransIdxLps[pState];
		}
		else
		{
			bin = mps;
			if ( pState < 62 )
			{
				pState++;
			}
		}

		states[ctxIdx] = ( byte ) ( ( pState << 1 ) | mps );
		while ( _range < 256 )
		{
			_range <<= 1;
			_offset = ( _offset << 1 ) | ReadBit();
		}

		return bin;
	}

	public int DecodeBypass()
	{
		_offset = ( _offset << 1 ) | ReadBit();
		if ( _offset >= _range )
		{
			_offset -= _range;
			return 1;
		}

		return 0;
	}

	/// <summary>Bypass bins as an unsigned number, first bin most significant (0 to 32 bins)</summary>
	public uint DecodeBypassBits(int count)
	{
		uint value = 0;
		for ( var i = 0; i < count; i++ )
		{
			value = ( value << 1 ) | ( uint ) DecodeBypass();
		}

		return value;
	}

	/// <summary>end_of_slice_segment_flag, end_of_subset_one_bit and pcm_flag</summary>
	public int DecodeTerminate()
	{
		_range -= 2;
		if ( _offset >= _range )
		{
			return 1;
		}

		while ( _range < 256 )
		{
			_range <<= 1;
			_offset = ( _offset << 1 ) | ReadBit();
		}

		return 0;
	}
}
