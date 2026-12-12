using System;
using System.Collections.Generic;
using System.IO;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>
///     Appends IFDs and data blocks to a little endian TIFF in memory. Children are written
///     before the parents that point at them, so every offset is known when it is needed.
/// </summary>
internal sealed class SyntheticTiff
{
	private readonly List<byte> _bytes = [];

	private readonly bool _big;

	/// <param name="magic">The two bytes after the byte order mark, as a little endian word</param>
	/// <param name="bigEndian">Entries are given little endian and swapped on the way out</param>
	public SyntheticTiff(ushort magic = 42, bool bigEndian = false)
	{
		_big = bigEndian;
		var mark = ( byte ) ( bigEndian ? 'M' : 'I' );
		_bytes.AddRange([mark, mark]);
		_bytes.AddRange(Order(BitConverter.GetBytes(magic)));
		_bytes.AddRange(BitConverter.GetBytes(0u));
	}

	private byte[] Order(byte[] littleEndian)
	{
		if ( !_big )
		{
			return littleEndian;
		}

		var copy = ( byte[] ) littleEndian.Clone();
		Array.Reverse(copy);
		return copy;
	}

	private static int ElementSize(ushort type) => type switch
	{
		3 or 8 => 2,
		4 or 9 or 11 => 4,
		5 or 10 => 4,
		12 => 8,
		_ => 1
	};

	/// <summary>Swaps every element of a value to the byte order of the file</summary>
	private byte[] Swap(SyntheticNef.Entry e)
	{
		var size = ElementSize(e.Type);
		if ( !_big || size == 1 )
		{
			return e.Payload;
		}

		var result = ( byte[] ) e.Payload.Clone();
		for ( var i = 0; i + size <= result.Length; i += size )
		{
			Array.Reverse(result, i, size);
		}

		return result;
	}

	public int Position => _bytes.Count;

	public int Append(byte[] data)
	{
		var offset = _bytes.Count;
		_bytes.AddRange(data);
		if ( _bytes.Count % 2 == 1 )
		{
			_bytes.Add(0);
		}

		return offset;
	}

	/// <summary>Size an IFD will take, so a sibling structure can be placed behind it</summary>
	public static int IfdLength(List<SyntheticNef.Entry> entries)
	{
		var length = 2 + ( entries.Count * 12 ) + 4;
		foreach ( var e in entries )
		{
			if ( e.Payload.Length > 4 )
			{
				length += e.Payload.Length + ( e.Payload.Length % 2 );
			}
		}

		return length;
	}

	/// <param name="entries">Entries of the directory</param>
	/// <param name="baseOffset">Offsets in the entries count from here (a MakerNote start)</param>
	public int WriteIfd(List<SyntheticNef.Entry> entries, int baseOffset = 0)
	{
		var sorted = new List<SyntheticNef.Entry>(entries);
		sorted.Sort((a, b) => a.Tag.CompareTo(b.Tag));
		var ifdOffset = _bytes.Count;
		var payloadOffset = ifdOffset + 2 + ( sorted.Count * 12 ) + 4;
		var payloads = new List<byte>();
		using var ms = new MemoryStream();
		using var w = new BinaryWriter(ms);
		w.Write(Order(BitConverter.GetBytes(( ushort ) sorted.Count)));
		foreach ( var e in sorted )
		{
			w.Write(Order(BitConverter.GetBytes(e.Tag)));
			w.Write(Order(BitConverter.GetBytes(e.Type)));
			w.Write(Order(BitConverter.GetBytes(e.Count)));
			if ( e.Payload.Length <= 4 )
			{
				var inline = new byte[4];
				Swap(e).CopyTo(inline, 0);
				w.Write(inline);
				continue;
			}

			w.Write(Order(BitConverter.GetBytes(( uint ) ( payloadOffset + payloads.Count - baseOffset ))));
			payloads.AddRange(Swap(e));
			if ( payloads.Count % 2 == 1 )
			{
				payloads.Add(0);
			}
		}

		w.Write(0u);
		w.Write(payloads.ToArray());
		_bytes.AddRange(ms.ToArray());
		return ifdOffset;
	}

	public byte[] Finish(int ifd0)
	{
		var result = _bytes.ToArray();
		Order(BitConverter.GetBytes(( uint ) ifd0)).CopyTo(result, 4);
		return result;
	}

	/// <summary>An entry whose four byte value is an offset (or a count of one)</summary>
	public static SyntheticNef.Entry Pointer(ushort tag, ushort type, uint count, int offset) =>
		new(tag, type, count, BitConverter.GetBytes(( uint ) offset));

	public static SyntheticNef.Entry Rational(ushort tag, params uint[] values)
	{
		var bytes = new List<byte>();
		foreach ( var v in values )
		{
			bytes.AddRange(BitConverter.GetBytes(v));
			bytes.AddRange(BitConverter.GetBytes(1u));
		}

		return new SyntheticNef.Entry(tag, 5, ( uint ) values.Length, bytes.ToArray());
	}

	/// <summary>Exif CFAPattern: 2x2 dimensions followed by the colour of each cell</summary>
	public static SyntheticNef.Entry CfaPattern(byte c0, byte c1, byte c2, byte c3) =>
		SyntheticNef.Undefined(41730, [2, 0, 2, 0, c0, c1, c2, c3]);

	/// <summary>Overwrites the inline value of a single SHORT or LONG entry in a little endian file</summary>
	public static void PatchValue(byte[] file, ushort tag, uint value)
	{
		for ( var i = 8; i < file.Length - 12; i++ )
		{
			var type = file[i + 2];
			if ( file[i] == ( byte ) tag && file[i + 1] == tag >> 8 && type is 3 or 4 &&
				 file[i + 3] == 0 && file[i + 4] == 1 && file[i + 5] == 0 && file[i + 6] == 0 &&
				 file[i + 7] == 0 )
			{
				BitConverter.GetBytes(value).CopyTo(file, i + 8);
				return;
			}
		}

		throw new InvalidOperationException("tag not found");
	}

	/// <summary>
	///     Gives an entry another tag number so that readers no longer find it. Searches from the
	///     end, where the directories are, to stay clear of pixel data. Little endian files.
	/// </summary>
	public static void RenameTag(byte[] file, ushort tag)
	{
		for ( var i = file.Length - 12; i >= 8; i-- )
		{
			if ( file[i] == ( byte ) tag && file[i + 1] == tag >> 8 && file[i + 2] is >= 1 and <= 12 &&
				 file[i + 3] == 0 )
			{
				file[i] = 0xF0;
				file[i + 1] = 0xFF;
				return;
			}
		}

		throw new InvalidOperationException("tag not found");
	}
}
