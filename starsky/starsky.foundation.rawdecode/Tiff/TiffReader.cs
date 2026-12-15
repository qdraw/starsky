using System;
using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.rawdecode.Tiff;

internal readonly record struct TiffEntry(ushort Tag, ushort Type, uint Count, long DataOffset);

internal sealed class TiffIfd(TiffReader reader)
{
	public Dictionary<ushort, TiffEntry> Entries { get; } = new();
	public List<long> SubIfdOffsets { get; } = new();

	public bool Has(ushort tag) => Entries.ContainsKey(tag);

	public uint[]? UInts(ushort tag) =>
		Entries.TryGetValue(tag, out var e) ? reader.ReadUInts(e) : null;

	public double[]? Doubles(ushort tag) =>
		Entries.TryGetValue(tag, out var e) ? reader.ReadDoubles(e) : null;

	public string? Ascii(ushort tag) =>
		Entries.TryGetValue(tag, out var e) ? reader.ReadAscii(e) : null;

	public uint UInt(ushort tag, uint fallback)
	{
		var values = UInts(tag);
		return values is { Length: > 0 } ? values[0] : fallback;
	}
}

/// <summary>Minimal classic-TIFF structure reader with bounds checks on every access</summary>
internal sealed class TiffReader
{
	private const int MaxIfds = 64;
	private const int MaxEntries = 1024;
	private const uint MaxValues = 1 << 24;

	private readonly byte[] _data;

	/// <summary>
	///     Panasonic (magic 0x55) and Olympus (0x4f52) use a classic TIFF structure behind a
	///     different version number; <paramref name="anyMagic" /> accepts those.
	/// </summary>
	public TiffReader(byte[] data, bool anyMagic = false)
	{
		_data = data;
		if ( data.Length < 8 )
		{
			throw new InvalidDataException("Not a TIFF: too short");
		}

		Little = data[0] == 'I' && data[1] == 'I';
		if ( !Little && !( data[0] == 'M' && data[1] == 'M' ) )
		{
			throw new InvalidDataException("Not a TIFF: bad byte order mark");
		}

		if ( !anyMagic && U16(2) != 42 )
		{
			throw new NotSupportedException("Only classic TIFF (magic 42) is supported");
		}
	}

	/// <summary>A reader over a structure that has no TIFF header (maker notes), byte order given</summary>
	private TiffReader(byte[] data, bool little, bool headerless)
	{
		_data = data;
		Little = little && headerless;
	}

	public static TiffReader ForMakerNote(byte[] data, bool little) => new(data, little, true);

	public bool Little { get; }
	public byte[] Data => _data;

	public ushort U16(long offset)
	{
		Check(offset, 2);
		return Little
			? ( ushort ) ( _data[offset] | ( _data[offset + 1] << 8 ) )
			: ( ushort ) ( ( _data[offset] << 8 ) | _data[offset + 1] );
	}

	public uint U32(long offset)
	{
		Check(offset, 4);
		return Little
			? ( uint ) ( _data[offset] | ( _data[offset + 1] << 8 ) | ( _data[offset + 2] << 16 ) |
					   ( _data[offset + 3] << 24 ) )
			: ( uint ) ( ( _data[offset] << 24 ) | ( _data[offset + 1] << 16 ) |
					   ( _data[offset + 2] << 8 ) | _data[offset + 3] );
	}

	private byte U8(long offset)
	{
		Check(offset, 1);
		return _data[offset];
	}

	private void Check(long offset, long length)
	{
		if ( offset < 0 || offset + length > _data.Length )
		{
			throw new InvalidDataException($"Read outside file at {offset}+{length}");
		}
	}

	/// <summary>Walks IFD0, its chain and all SubIFDs; every IFD is visited at most once</summary>
	public List<TiffIfd> ReadAllIfds()
	{
		var result = new List<TiffIfd>();
		var visited = new HashSet<long>();
		var queue = new Queue<long>();
		queue.Enqueue(U32(4));
		while ( queue.Count > 0 && result.Count < MaxIfds )
		{
			var offset = queue.Dequeue();
			if ( offset == 0 || !visited.Add(offset) )
			{
				continue;
			}

			var ifd = ReadIfd(offset, out var next);
			result.Add(ifd);
			queue.Enqueue(next);
			foreach ( var sub in ifd.SubIfdOffsets )
			{
				queue.Enqueue(sub);
			}
		}

		return result;
	}

	/// <summary>Reads a single IFD at an absolute offset (EXIF IFD, MakerNote IFD, ...)</summary>
	public TiffIfd ReadIfdAt(long offset) => ReadIfd(offset, out _);

	public string ReadAscii(TiffEntry e)
	{
		if ( e.Count > 4096 )
		{
			return string.Empty;
		}

		Check(e.DataOffset, e.Count);
		var text = System.Text.Encoding.Latin1.GetString(_data, ( int ) e.DataOffset, ( int ) e.Count);
		var end = text.IndexOf('\0');
		return ( end >= 0 ? text[..end] : text ).Trim();
	}

	private TiffIfd ReadIfd(long offset, out long next)
	{
		var ifd = new TiffIfd(this);
		var count = U16(offset);
		if ( count > MaxEntries )
		{
			throw new InvalidDataException("Implausible IFD entry count");
		}

		for ( var i = 0; i < count; i++ )
		{
			var pos = offset + 2 + ( i * 12L );
			var tag = U16(pos);
			var type = U16(pos + 2);
			var n = U32(pos + 4);
			var size = TypeSize(type) * ( long ) n;
			var dataOffset = size <= 4 ? pos + 8 : U32(pos + 8);
			ifd.Entries[tag] = new TiffEntry(tag, type, n, dataOffset);
		}

		if ( ifd.Entries.TryGetValue(330, out var sub) )
		{
			foreach ( var value in ReadUInts(sub) )
			{
				ifd.SubIfdOffsets.Add(value);
			}
		}

		next = U32(offset + 2 + ( count * 12L ));
		return ifd;
	}

	private static int TypeSize(ushort type) => type switch
	{
		1 or 2 or 6 or 7 => 1,
		3 or 8 => 2,
		4 or 9 or 11 or 13 => 4,
		5 or 10 or 12 or 16 or 17 or 18 => 8,
		_ => 1
	};

	public uint[] ReadUInts(TiffEntry e)
	{
		if ( e.Count > MaxValues )
		{
			throw new InvalidDataException("Implausible value count");
		}

		var result = new uint[e.Count];
		for ( var i = 0; i < result.Length; i++ )
		{
			var o = e.DataOffset + ( i * ( long ) TypeSize(e.Type) );
			result[i] = e.Type switch
			{
				1 or 2 or 6 or 7 => U8(o),
				3 or 8 => U16(o),
				_ => U32(o)
			};
		}

		return result;
	}

	public double[] ReadDoubles(TiffEntry e)
	{
		if ( e.Count > MaxValues )
		{
			throw new InvalidDataException("Implausible value count");
		}

		var result = new double[e.Count];
		for ( var i = 0; i < result.Length; i++ )
		{
			var o = e.DataOffset + ( i * ( long ) TypeSize(e.Type) );
			switch ( e.Type )
			{
				case 5:
					var den = U32(o + 4);
					result[i] = den == 0 ? 0 : U32(o) / ( double ) den;
					break;
				case 10:
					var sden = ( int ) U32(o + 4);
					result[i] = sden == 0 ? 0 : ( int ) U32(o) / ( double ) sden;
					break;
				case 11:
					result[i] = BitConverter.Int32BitsToSingle(( int ) U32(o));
					break;
				case 8:
					result[i] = ( short ) U16(o);
					break;
				case 12:
					var (first, second) = Little ? (U32(o), U32(o + 4)) : (U32(o + 4), U32(o));
					result[i] = BitConverter.Int64BitsToDouble(( long ) ( ( ( ulong ) second << 32 ) | first ));
					break;
				case 9:
					result[i] = ( int ) U32(o);
					break;
				default:
					result[i] = ReadUInts(e with { Count = 1, DataOffset = o })[0];
					break;
			}
		}

		return result;
	}
}
