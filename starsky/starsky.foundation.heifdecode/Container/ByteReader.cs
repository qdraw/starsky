using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace starsky.foundation.heifdecode.Container;

/// <summary>
///     Big endian reader over a slice of a byte array. Every read is bounds checked and
///     throws <see cref="InvalidDataException" />, so a truncated or hostile file never
///     reads outside its own bytes.
/// </summary>
internal sealed class ByteReader
{
	private readonly byte[] _data;

	public ByteReader(byte[] data) : this(data, 0, data.Length)
	{
	}

	public ByteReader(byte[] data, int start, int end)
	{
		if ( start < 0 || end < start || end > data.Length )
		{
			throw new InvalidDataException("Range outside the data");
		}

		_data = data;
		Position = start;
		End = end;
	}

	public int Position { get; set; }
	public int End { get; }
	public int Remaining => End - Position;

	private void Require(long count)
	{
		if ( count < 0 || count > Remaining )
		{
			throw new InvalidDataException("Unexpected end of data");
		}
	}

	public byte U8()
	{
		Require(1);
		return _data[Position++];
	}

	public ushort U16()
	{
		Require(2);
		var value = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(Position, 2));
		Position += 2;
		return value;
	}

	public uint U32()
	{
		Require(4);
		var value = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(Position, 4));
		Position += 4;
		return value;
	}

	public ulong U64()
	{
		Require(8);
		var value = BinaryPrimitives.ReadUInt64BigEndian(_data.AsSpan(Position, 8));
		Position += 8;
		return value;
	}

	public short S16() => unchecked(( short ) U16());
	public int S32() => unchecked(( int ) U32());

	/// <summary>Field whose width is chosen by the file (iloc): 0 reads nothing and gives 0</summary>
	public ulong UnsignedOfSize(int size)
	{
		return size switch
		{
			0 => 0,
			1 => U8(),
			2 => U16(),
			3 => ( ( ulong ) U16() << 8 ) | U8(),
			4 => U32(),
			8 => U64(),
			_ => throw new InvalidDataException($"Unsupported field size {size}")
		};
	}

	public string FourCc()
	{
		Require(4);
		var text = Encoding.Latin1.GetString(_data, Position, 4);
		Position += 4;
		return text;
	}

	/// <summary>Zero terminated; an unterminated string takes the rest</summary>
	public string CString()
	{
		var end = Array.IndexOf(_data, ( byte ) 0, Position, Remaining);
		var length = end < 0 ? Remaining : end - Position;
		var text = Encoding.UTF8.GetString(_data, Position, length);
		Position += end < 0 ? length : length + 1;
		return text;
	}

	public byte[] Bytes(int count)
	{
		Require(count);
		var copy = _data.AsSpan(Position, count).ToArray();
		Position += count;
		return copy;
	}

	public void Skip(long count)
	{
		Require(count);
		Position += ( int ) count;
	}

	/// <summary>Rest of this reader as a new array</summary>
	public byte[] Rest() => Bytes(Remaining);

	/// <summary>Version and 24 bit flags of an ISO FullBox</summary>
	public (int Version, int Flags) FullBoxHeader()
	{
		var word = U32();
		return ( ( int ) ( word >> 24 ), ( int ) ( word & 0xFFFFFF ) );
	}
}
