using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     MSB first bit reader with the Exp-Golomb codes of H.265 clause 9.2. Reading past the end
///     throws <see cref="InvalidDataException" />.
/// </summary>
internal sealed class BitReader
{
	private readonly byte[] _data;
	private readonly long _endBit;
	private long _bit;

	public BitReader(byte[] data, int start = 0)
	{
		_data = data;
		_bit = ( long ) start * 8;
		_endBit = ( long ) data.Length * 8;
	}

	public long BitPosition => _bit;
	public long BitsLeft => _endBit - _bit;
	public bool IsByteAligned => ( _bit & 7 ) == 0;

	/// <summary>Index of the byte that holds the next bit</summary>
	public int BytePosition => ( int ) ( _bit >> 3 );

	public int ReadBit()
	{
		if ( _bit >= _endBit )
		{
			throw new InvalidDataException("Unexpected end of bitstream");
		}

		var value = ( _data[_bit >> 3] >> ( 7 - ( int ) ( _bit & 7 ) ) ) & 1;
		_bit++;
		return value;
	}

	public bool ReadFlag() => ReadBit() == 1;

	/// <param name="count">0 to 32</param>
	public uint ReadBits(int count)
	{
		if ( count is < 0 or > 32 )
		{
			throw new InvalidDataException($"Cannot read {count} bits at once");
		}

		if ( count > BitsLeft )
		{
			throw new InvalidDataException("Unexpected end of bitstream");
		}

		ulong value = 0;
		for ( var i = 0; i < count; i++ )
		{
			value = ( value << 1 ) | ( uint ) ReadBit();
		}

		return ( uint ) value;
	}

	public void Skip(int count)
	{
		if ( count < 0 || count > BitsLeft )
		{
			throw new InvalidDataException("Unexpected end of bitstream");
		}

		_bit += count;
	}

	/// <summary>ue(v)</summary>
	public int ReadUe()
	{
		var zeros = 0;
		while ( ReadBit() == 0 )
		{
			zeros++;
			if ( zeros > 31 )
			{
				throw new InvalidDataException("Invalid Exp-Golomb code");
			}
		}

		var value = ( ( 1L << zeros ) - 1 ) + ReadBits(zeros);
		if ( value > int.MaxValue )
		{
			throw new InvalidDataException("Exp-Golomb value out of range");
		}

		return ( int ) value;
	}

	/// <summary>ue(v) that must be within 0..<paramref name="max" />: parameter sets are untrusted input</summary>
	public int ReadUe(int max, string name)
	{
		var value = ReadUe();
		if ( value > max )
		{
			throw new InvalidDataException($"{name} is {value}, at most {max} is allowed");
		}

		return value;
	}

	/// <summary>se(v)</summary>
	public int ReadSe()
	{
		long k = ReadUe();
		return ( int ) ( ( k & 1 ) == 1 ? ( k + 1 ) / 2 : -( k / 2 ) );
	}

	public int ReadSe(int min, int max, string name)
	{
		var value = ReadSe();
		if ( value < min || value > max )
		{
			throw new InvalidDataException($"{name} is {value}, allowed is {min}..{max}");
		}

		return value;
	}
}
