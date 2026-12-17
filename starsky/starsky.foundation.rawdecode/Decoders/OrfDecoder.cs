using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using starsky.foundation.rawdecode.Codecs;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Olympus ORF: a TIFF with version number 0x4f52 ("RO") or 0x5352 ("RS"). Supports the
///     uncompressed 16 bit word layout (E-1) and the 12/14 bit prefix code of the E-5xx/E-P/E-M
///     generation. The packed 12 bit layouts of the oldest bodies (E-300, E-500) are not supported.
/// </summary>
internal static class OrfDecoder
{
	private const ushort TagExifIfd = 34665;
	private const ushort TagMakerNote = 37500;
	private const ushort TagStripOffsets = 273;
	private const ushort TagStripBytes = 279;
	private const ushort TagSubIfdImageProcessing = 0x2040;
	private const ushort MainBlackLevel = 0x1012;
	private const ushort MainRedBalance = 0x1017;
	private const ushort MainBlueBalance = 0x1018;
	private const ushort MainValidBits = 0x102c;
	private const ushort IpWhiteBalance = 0x0100;
	private const ushort IpBlackLevel = 0x0600;
	private const ushort IpValidBits = 0x0611;
	private const ushort IpCropLeft = 0x0612;
	private const ushort IpCropTop = 0x0613;
	private const ushort IpCropWidth = 0x0614;
	private const ushort IpCropHeight = 0x0615;
	private const ushort IpFirstCodeParameter = 0x0640;

	/// <summary>The four byte magic: little endian "IIRO" / "IIRS", big endian "MMOR" / "MMSR"</summary>
	private static readonly HashSet<string> Magics = ["IIRO", "IIRS", "MMOR", "MMSR"];

	public static bool IsOrf(byte[] data) =>
		data.Length > 16 && Magics.Contains(Encoding.Latin1.GetString(data, 0, 4));

	public static RawImage Decode(byte[] data)
	{
		if ( !IsOrf(data) )
		{
			throw new InvalidDataException("Not an Olympus ORF file");
		}

		var tiff = new TiffReader(data, true);
		var ifd0 = tiff.ReadIfdAt(tiff.U32(4));
		var width = ( int ) ifd0.UInt(256, 0);
		var height = ( int ) ifd0.UInt(257, 0);
		if ( width < 16 || height < 16 )
		{
			throw new InvalidDataException("Implausible ORF dimensions");
		}

		RawLimits.CheckImage(width, height, 1, data.Length);

		var note = ReadMakerNote(tiff, ifd0);
		var processing = note.SubIfd(TagSubIfdImageProcessing);
		var bits = ( int ) ( processing?.UInt(IpValidBits, 0) ?? 0 );
		if ( bits == 0 )
		{
			bits = ( int ) note.Main.UInt(MainValidBits, 12);
		}

		if ( bits is < 10 or > 14 )
		{
			throw new NotSupportedException($"ORF with {bits} bit data is not supported");
		}

		var stream = ReadStrips(data, ifd0);
		ushort[] mosaic;
		if ( stream.Length == ( long ) width * height * 2 )
		{
			mosaic = ReadWords(stream, width * height, tiff.Little, 16 - bits);
		}
		else if ( processing != null && processing.Has(IpFirstCodeParameter + 0x13) )
		{
			mosaic = OlympusCompressedDecoder.Decode(stream, 0, stream.Length, width, height,
				ReadCodeParameters(processing));
		}
		else
		{
			throw new NotSupportedException("This Olympus ORF layout is not supported");
		}

		var cfa = ExifCfa.Read(tiff, ifd0) ?? [0, 1, 1, 2];
		var black = ReadBlack(note, processing, bits);
		var raw = new RawImage
		{
			Make = ifd0.Ascii(271) ?? "OLYMPUS",
			Model = ifd0.Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = PerCell(cfa, black),
			WhiteLevel = ( 1 << bits ) - 1,
			AsShotNeutral = ReadNeutral(note, processing),
			Orientation = ( int ) Math.Clamp(ifd0.UInt(274, 1), 1, 8)
		};
		return CropToActive(raw, processing, black);
	}

	private static OlympusNote ReadMakerNote(TiffReader tiff, TiffIfd ifd0)
	{
		if ( !ifd0.Entries.TryGetValue(TagExifIfd, out var exifEntry) )
		{
			throw new InvalidDataException("ORF without Exif data");
		}

		var exif = tiff.ReadIfdAt(tiff.U32(exifEntry.DataOffset));
		if ( !exif.Entries.TryGetValue(TagMakerNote, out var entry) || entry.Count < 16 ||
			 entry.DataOffset + entry.Count > tiff.Data.Length )
		{
			throw new InvalidDataException("ORF without MakerNote");
		}

		var start = ( int ) entry.DataOffset;
		var data = tiff.Data;
		if ( data[start] == 'O' && data[start + 1] == 'L' && data[start + 2] == 'Y' &&
			 data[start + 3] == 'M' && data[start + 4] == 'P' && data[start + 5] == 0 )
		{
			// Version 1: entries at +8 with offsets from the start of the file
			return new OlympusNote(tiff, tiff.ReadIfdAt(start + 8));
		}

		if ( System.Text.Encoding.ASCII.GetString(data, start, 8) == "OLYMPUS\0" )
		{
			// Version 2: its own byte order mark and offsets from the start of the note
			var sub = new byte[entry.Count];
			Array.Copy(data, start, sub, 0, sub.Length);
			var reader = TiffReader.ForMakerNote(sub, sub[8] == 'I');
			return new OlympusNote(reader, reader.ReadIfdAt(12));
		}

		throw new NotSupportedException("Unknown Olympus MakerNote layout");
	}

	/// <summary>The entries of a MakerNote and the reader that resolves their offsets</summary>
	private sealed record OlympusNote(TiffReader Reader, TiffIfd Main)
	{
		public TiffIfd? SubIfd(ushort tag)
		{
			if ( !Main.Entries.TryGetValue(tag, out var e) )
			{
				return null;
			}

			// Type IFD (13) holds the offset; the old layout stores the directory in place
			var offset = e.Type == 13 ? Reader.U32(e.DataOffset) : e.DataOffset;
			return Reader.ReadIfdAt(offset);
		}
	}

	/// <summary>Strips are stored one after another; join them in case they are separate</summary>
	private static byte[] ReadStrips(byte[] data, TiffIfd ifd0)
	{
		var offsets = ifd0.UInts(TagStripOffsets);
		var counts = ifd0.UInts(TagStripBytes);
		if ( offsets is not { Length: > 0 } || counts == null || counts.Length != offsets.Length )
		{
			throw new InvalidDataException("ORF without strips");
		}

		long total = 0;
		for ( var i = 0; i < offsets.Length; i++ )
		{
			if ( offsets[i] + ( long ) counts[i] > data.Length )
			{
				throw new InvalidDataException("ORF strip outside the file");
			}

			total += counts[i];
		}

		if ( total > data.Length )
		{
			throw new InvalidDataException("Implausible ORF strip size");
		}

		var stream = new byte[total];
		var position = 0;
		for ( var i = 0; i < offsets.Length; i++ )
		{
			Array.Copy(data, offsets[i], stream, position, counts[i]);
			position += ( int ) counts[i];
		}

		return stream;
	}

	private static ushort[] ReadWords(byte[] stream, int count, bool little, int shift)
	{
		var result = new ushort[count];
		for ( var i = 0; i < count; i++ )
		{
			var a = stream[2 * i];
			var b = stream[( 2 * i ) + 1];
			var word = little ? a | ( b << 8 ) : ( a << 8 ) | b;
			result[i] = ( ushort ) ( word >> shift );
		}

		return result;
	}

	private static OlympusCompressedDecoder.Parameters ReadCodeParameters(TiffIfd ip)
	{
		int V(int index) => ( int ) ip.UInt(( ushort ) ( IpFirstCodeParameter + index ), 0);

		// Tag ids are 0x640-0x649 and 0x650-0x653: hexadecimal, so index 0x10 is tag 0x650
		return new OlympusCompressedDecoder.Parameters
		{
			T640 = V(0x0),
			T641 = V(0x1),
			T642 = V(0x2),
			T643 = V(0x3),
			T644 = V(0x4),
			T645 = V(0x5),
			T646 = V(0x6),
			T647 = V(0x7),
			T648 = V(0x8),
			T649 = V(0x9),
			T650 = V(0x10),
			T651 = V(0x11),
			T652 = V(0x12),
			T653 = V(0x13)
		};
	}

	/// <summary>Red, green and blue black level; the tags hold the 12 bit value</summary>
	private static double[] ReadBlack(OlympusNote note, TiffIfd? processing, int bits)
	{
		var values = processing?.UInts(IpBlackLevel) ?? note.Main.UInts(MainBlackLevel);
		var scale = 1 << Math.Max(0, bits - 12);
		if ( values is not { Length: >= 4 } )
		{
			return [0, 0, 0];
		}

		return
		[
			values[0] * scale, ( values[1] + values[2] ) / 2.0 * scale, values[3] * scale
		];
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

	/// <summary>Red and blue gain relative to green, in units of 1/256</summary>
	private static double[]? ReadNeutral(OlympusNote note, TiffIfd? processing)
	{
		var wb = processing?.UInts(IpWhiteBalance);
		double red = wb is { Length: >= 2 } ? wb[0] : note.Main.UInt(MainRedBalance, 0);
		double blue = wb is { Length: >= 2 } ? wb[1] : note.Main.UInt(MainBlueBalance, 0);

		return red > 0 && blue > 0 ? [256 / red, 1, 256 / blue] : null;
	}

	/// <summary>The camera's own crop drops the optical black border</summary>
	private static RawImage CropToActive(RawImage raw, TiffIfd? processing, double[] black)
	{
		if ( processing == null || !processing.Has(IpCropWidth) || !processing.Has(IpCropHeight) )
		{
			return raw;
		}

		int left = ( int ) processing.UInt(IpCropLeft, 0), top = ( int ) processing.UInt(IpCropTop, 0);
		int w = ( int ) processing.UInt(IpCropWidth, 0), h = ( int ) processing.UInt(IpCropHeight, 0);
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
