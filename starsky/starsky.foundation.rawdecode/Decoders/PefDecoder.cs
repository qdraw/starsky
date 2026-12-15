using System;
using System.IO;
using System.Text;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Pentax PEF (and the Ricoh era files): a plain TIFF whose first IFD holds the sensor data.
///     Supported: 12 bit packed ("PackBits" tag value, e.g. *ist DL) and the Pentax compressed
///     Huffman variant (tag value 65535, e.g. K-3). Lossy sensor-data compression of the newest
///     bodies is not supported.
/// </summary>
internal static class PefDecoder
{
	private const ushort TagExifIfd = 34665;
	private const ushort TagMakerNote = 37500;
	private const ushort CompressionPentax = 65535;
	private const ushort CompressionPackedByte = 32773;
	private const ushort NoteBlack = 0x0200;
	private const ushort NoteWhiteBalance = 0x0201;
	private const ushort NoteHuffman = 0x0220;
	private const ushort NoteCropOrigin = 0x0038;
	private const ushort NoteCropSize = 0x0039;
	private const int HuffmanBits = 12;

	public static bool IsPef(byte[] data)
	{
		try
		{
			var tiff = new TiffReader(data);
			var ifd0 = tiff.ReadIfdAt(tiff.U32(4));
			var make = ifd0.Ascii(271) ?? string.Empty;
			var compression = ifd0.UInt(259, 0);
			// Newer bodies are made by Ricoh Imaging but still write Pentax files
			return ( make.StartsWith("PENTAX", StringComparison.OrdinalIgnoreCase) ||
					 make.StartsWith("RICOH", StringComparison.OrdinalIgnoreCase) ) &&
				   !ifd0.Has(50706) &&
				   compression is CompressionPentax or CompressionPackedByte;
		}
		catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
		{
			return false;
		}
	}

	public static RawImage Decode(byte[] data)
	{
		var tiff = new TiffReader(data);
		var ifd0 = tiff.ReadIfdAt(tiff.U32(4));
		var width = ( int ) ifd0.UInt(256, 0);
		var height = ( int ) ifd0.UInt(257, 0);
		var bits = ( int ) ifd0.UInt(258, 0);
		if ( width < 16 || height < 16 || bits is not ( 12 or 14 ) )
		{
			throw new InvalidDataException("Implausible PEF raw description");
		}

		RawLimits.CheckImage(width, height, 1, data.Length);

		var offset = ifd0.UInt(273, 0);
		var length = ifd0.UInt(279, 0);
		if ( offset == 0 || offset >= data.Length )
		{
			throw new InvalidDataException("PEF without raw data");
		}

		if ( length == 0 || offset + ( long ) length > data.Length )
		{
			length = ( uint ) ( data.Length - offset );
		}

		var note = ReadMakerNote(tiff, ifd0);
		var compression = ifd0.UInt(259, 0);
		ushort[] mosaic;
		if ( compression == CompressionPentax )
		{
			mosaic = DecodeHuffman(data, ( int ) offset, ( int ) length, width, height, ReadHuffman(note));
		}
		else if ( compression == CompressionPackedByte && bits == 12 &&
				  length >= ( long ) width * height * 3 / 2 )
		{
			mosaic = ReadPacked12(data, ( int ) offset, width, height);
		}
		else
		{
			throw new NotSupportedException("This Pentax PEF layout is not supported");
		}

		var cfa = ExifCfa.Read(tiff, ifd0) ?? [0, 1, 1, 2];
		var black = ReadBlack(note);
		var raw = new RawImage
		{
			// Ricoh Imaging makes the newer bodies but the colour data is Pentax's
			Make = "PENTAX",
			Model = ifd0.Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = PerCell(cfa, black),
			WhiteLevel = ( 1 << bits ) - 1,
			AsShotNeutral = ReadNeutral(note),
			Orientation = ( int ) Math.Clamp(ifd0.UInt(274, 1), 1, 8)
		};
		return CropToActive(raw, note, black);
	}

	private sealed record PentaxNote(TiffReader Reader, TiffIfd Main);

	/// <summary>
	///     Two layouts exist: "AOC" with offsets from the file start (older bodies) and
	///     "PENTAX " with its own byte order and offsets from the start of the note.
	/// </summary>
	private static PentaxNote ReadMakerNote(TiffReader tiff, TiffIfd ifd0)
	{
		if ( !ifd0.Entries.TryGetValue(TagExifIfd, out var exifEntry) )
		{
			throw new InvalidDataException("PEF without Exif data");
		}

		var exif = tiff.ReadIfdAt(tiff.U32(exifEntry.DataOffset));
		if ( !exif.Entries.TryGetValue(TagMakerNote, out var entry) || entry.Count < 16 ||
			 entry.DataOffset + entry.Count > tiff.Data.Length )
		{
			throw new InvalidDataException("PEF without MakerNote");
		}

		var data = tiff.Data;
		var start = ( int ) entry.DataOffset;
		if ( data[start] == 'A' && data[start + 1] == 'O' && data[start + 2] == 'C' &&
			 data[start + 3] == 0 )
		{
			var reader = TiffReader.ForMakerNote(data, data[start + 4] == 'I');
			return new PentaxNote(reader, reader.ReadIfdAt(start + 6));
		}

		if ( Encoding.ASCII.GetString(data, start, 8) == "PENTAX \0" )
		{
			var sub = new byte[entry.Count];
			Array.Copy(data, start, sub, 0, sub.Length);
			var reader = TiffReader.ForMakerNote(sub, sub[8] == 'I');
			return new PentaxNote(reader, reader.ReadIfdAt(10));
		}

		throw new NotSupportedException("Unknown Pentax MakerNote layout");
	}

	/// <summary>Code lengths of the differences: a table describing which bit patterns give which length</summary>
	private static ushort[] ReadHuffman(PentaxNote note)
	{
		if ( !note.Main.Entries.TryGetValue(NoteHuffman, out var e) )
		{
			throw new InvalidDataException("PEF without Huffman table");
		}

		var r = note.Reader;
		var p = e.DataOffset;
		var depth = ( r.U16(p) + 12 ) & 15;
		p += 2 + 12;
		var codes = new int[depth];
		var lengths = new int[depth];
		for ( var c = 0; c < depth; c++ )
		{
			codes[c] = r.U16(p + ( 2 * c ));
			lengths[c] = r.Data[p + ( 2 * depth ) + c];
			if ( codes[c] >= 1 << HuffmanBits || lengths[c] is < 1 or > HuffmanBits )
			{
				throw new InvalidDataException("Implausible Pentax Huffman table");
			}
		}

		var huff = new ushort[( 1 << HuffmanBits ) + 1];
		huff[0] = HuffmanBits;
		for ( var c = 0; c < depth; c++ )
		{
			var last = ( codes[c] + ( ( 1 << HuffmanBits ) >> lengths[c] ) - 1 ) & 4095;
			for ( var i = codes[c]; i <= last; )
			{
				huff[++i] = ( ushort ) ( ( lengths[c] << 8 ) | c );
			}
		}

		return huff;
	}

	/// <summary>
	///     Lossless-JPEG style difference coding; the first two columns start from the value two
	///     rows up, the rest from the pixel two columns to the left.
	/// </summary>
	private static ushort[] DecodeHuffman(byte[] data, int offset, int length, int width,
		int height, ushort[] huff)
	{
		var mosaic = new ushort[width * height];
		var bits = new BitSource(data, offset, offset + length);
		var vertical = new ushort[4];
		var horizontal = new ushort[2];
		for ( var row = 0; row < height; row++ )
		{
			RawDeadline.Check();
			for ( var col = 0; col < width; col++ )
			{
				var diff = ReadDifference(bits, huff);

				if ( col < 2 )
				{
					var index = ( ( row & 1 ) * 2 ) + col;
					vertical[index] = ( ushort ) ( vertical[index] + diff );
					horizontal[col] = vertical[index];
				}
				else
				{
					horizontal[col & 1] = ( ushort ) ( horizontal[col & 1] + diff );
				}

				mosaic[( row * width ) + col] = horizontal[col & 1];
			}
		}

		return mosaic;
	}

	/// <summary>Reads bits most significant first; past the end of the data it reads zeros</summary>
	private sealed class BitSource(byte[] data, int start, int end)
	{
		private uint _buffer;
		private int _count;
		private int _position = start;

		public uint Peek(int n)
		{
			while ( _count < n )
			{
				_buffer = ( _buffer << 8 ) + ( _position < end ? data[_position] : 0u );
				_position++;
				_count += 8;
			}

			return _buffer << ( 32 - _count ) >> ( 32 - n );
		}

		public void Skip(int n) => _count -= n;
	}

	private static int ReadDifference(BitSource bits, ushort[] huff)
	{
		var entry = huff[1 + bits.Peek(HuffmanBits)];
		bits.Skip(entry >> 8);
		// the symbol is the index of the code, at most 14, so the 16 bit escape does not occur
		var len = ( byte ) entry;
		if ( len == 0 )
		{
			return 0;
		}

		var diff = ( int ) bits.Peek(len);
		bits.Skip(len);
		return ( diff & ( 1 << ( len - 1 ) ) ) == 0 ? diff - ( ( 1 << len ) - 1 ) : diff;
	}

	/// <summary>12 bit values, two per three bytes, most significant bits first</summary>
	private static ushort[] ReadPacked12(byte[] data, int offset, int width, int height)
	{
		var count = width * height;
		var mosaic = new ushort[count];
		for ( var i = 0; i < count; i += 2 )
		{
			var p = offset + ( i / 2 * 3 );
			mosaic[i] = ( ushort ) ( ( data[p] << 4 ) | ( data[p + 1] >> 4 ) );
			if ( i + 1 < count )
			{
				mosaic[i + 1] = ( ushort ) ( ( ( data[p + 1] & 0xf ) << 8 ) | data[p + 2] );
			}
		}

		return mosaic;
	}

	/// <summary>Red, green and blue; the note stores them in R, G, G, B order</summary>
	private static double[] ReadBlack(PentaxNote note)
	{
		if ( !note.Main.Entries.TryGetValue(NoteBlack, out var e) || e.Count < 4 )
		{
			return [0, 0, 0];
		}

		var v = note.Reader.ReadUInts(e);
		return [v[0], ( v[1] + v[2] ) / 2.0, v[3]];
	}

	private static double[]? ReadNeutral(PentaxNote note)
	{
		if ( !note.Main.Entries.TryGetValue(NoteWhiteBalance, out var e) || e.Count < 4 )
		{
			return null;
		}

		var v = note.Reader.ReadUInts(e);
		var green = ( v[1] + v[2] ) / 2.0;
		return v[0] > 0 && v[3] > 0 && green > 0 ? [green / v[0], 1, green / v[3]] : null;
	}

	private static double[] PerCell(byte[] cfa, double[] rgb)
	{
		var result = new double[cfa.Length];
		for ( var i = 0; i < cfa.Length; i++ )
		{
			result[i] = rgb[cfa[i]];
		}

		return result;
	}

	/// <summary>
	///     The camera records the area its JPEG covers. The K-3 family does not, but its sensor
	///     has a four pixel shielded border on the left and right.
	/// </summary>
	private static RawImage CropToActive(RawImage raw, PentaxNote note, double[] black)
	{
		int left = 0, top = 0, w = raw.Width, h = raw.Height;
		if ( note.Main.Entries.TryGetValue(NoteCropOrigin, out var o) && o.Count >= 2 &&
			 note.Main.Entries.TryGetValue(NoteCropSize, out var s) && s.Count >= 2 )
		{
			var origin = note.Reader.ReadUInts(o);
			var size = note.Reader.ReadUInts(s);
			left = ( int ) origin[0];
			top = ( int ) origin[1];
			w = ( int ) size[0];
			h = ( int ) size[1];
		}
		else if ( raw.Width == 6080 && raw.Model.Contains("K-3", StringComparison.Ordinal) )
		{
			left = 4;
			w = 6040;
		}

		if ( !MosaicCrop.IsSmallerWindow(left, top, w, h, raw.Width, raw.Height, 16) )
		{
			return raw;
		}

		var (mosaic, cfa) = MosaicCrop.Crop(raw.Mosaic, raw.Width, raw.CfaPattern, left, top, w, h);
		return new RawImage
		{
			Make = raw.Make,
			Model = raw.Model,
			Width = w,
			Height = h,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = PerCell(cfa, black),
			WhiteLevel = raw.WhiteLevel,
			AsShotNeutral = raw.AsShotNeutral,
			Orientation = raw.Orientation
		};
	}
}
