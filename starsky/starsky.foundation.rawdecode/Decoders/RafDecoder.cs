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
///     Fujifilm RAF with a Bayer or X-Trans sensor: uncompressed (16 bit words, or 12 bit packed)
///     and lossless compressed X-Trans. Lossy compression and the old Super CCD files (FinePix E900)
///     are not supported.
/// </summary>
internal static class RafDecoder
{
	private const string Magic = "FUJIFILMCCD-RAW ";
	private const int HeaderSize = 108;
	private const ushort TagCropOrigin = 0x110;
	private const ushort TagCropSize = 0x111;
	private const ushort TagXTransLayout = 0x131;
	private const ushort TagRafData = 0xf000;
	private const ushort TagWidth = 0xf001;
	private const ushort TagHeight = 0xf002;
	private const ushort TagBits = 0xf003;
	private const ushort TagDataOffset = 0xf007;
	private const ushort TagDataSize = 0xf008;
	private const ushort TagBlack = 0xf00a;
	// 0xf00e is the as-shot white balance, 0xf00d the camera's automatic one (LibRaw: "As Shot" vs Auto)
	private const ushort TagWhiteBalanceAsShot = 0xf00e;
	private const ushort TagWhiteBalanceAuto = 0xf00d;

	public static bool IsRaf(byte[] data) =>
		data.Length > HeaderSize && Encoding.ASCII.GetString(data, 0, Magic.Length) == Magic;

	public static RawImage Decode(byte[] data)
	{
		if ( !IsRaf(data) )
		{
			throw new InvalidDataException("Not a RAF file");
		}

		long jpegOffset = U32(data, 84), headerOffset = U32(data, 92), cfaOffset = U32(data, 100);
		var model = Encoding.ASCII.GetString(data, 28, 32).TrimEnd('\0', ' ');
		var tags = ReadHeaderTags(data, headerOffset);

		var sub = ReadRawDescription(data, cfaOffset);
		var width = ( int ) sub.UInt(TagWidth, 0);
		var height = ( int ) sub.UInt(TagHeight, 0);
		var bits = ( int ) sub.UInt(TagBits, 0);
		if ( bits is not ( 12 or 14 or 16 ) )
		{
			throw new InvalidDataException("Implausible RAF raw dimensions");
		}

		RawLimits.CheckImage(width, height, 1, data.Length);

		var pixelOffset = cfaOffset + sub.UInt(TagDataOffset, 0);
		var pixelSize = ( long ) sub.UInt(TagDataSize, 0);
		if ( pixelOffset + pixelSize > data.Length )
		{
			throw new InvalidDataException("RAF pixel data outside file");
		}

		var layout = ReadCfa(tags);
		var mosaic = DecodePixels(data, pixelOffset, pixelSize, width, height, bits, layout);

		var cfa = layout;
		var period = CfaLayout.Period(cfa);
		var black = AverageBlack(sub.UInts(TagBlack));
		var raw = new RawImage
		{
			Make = "FUJIFILM",
			Model = model,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = Uniform(black, period),
			WhiteLevel = ( 1 << bits ) - 1,
			AsShotNeutral = ReadNeutral(sub.UInts(TagWhiteBalanceAsShot)) ??
							ReadNeutral(sub.UInts(TagWhiteBalanceAuto)),
			Orientation = ReadOrientation(data, jpegOffset)
		};
		return CropToImage(raw, tags);
	}

	/// <summary>
	///     The block with the pixels starts with a little endian TIFF of its own that describes
	///     them (sub-IFD of the entry 0xf000).
	/// </summary>
	private static TiffIfd ReadRawDescription(byte[] data, long cfaOffset)
	{
		const int metaSize = 2048;
		if ( cfaOffset <= 0 || cfaOffset + metaSize > data.Length ||
			 data[cfaOffset] != 'I' || data[cfaOffset + 1] != 'I' )
		{
			throw new NotSupportedException(
				"This Fujifilm file (Super CCD, e.g. FinePix) is not supported");
		}

		var meta = new byte[metaSize];
		Array.Copy(data, cfaOffset, meta, 0, metaSize);
		var reader = new TiffReader(meta);
		var top = reader.ReadIfdAt(reader.U32(4));
		if ( !top.Entries.TryGetValue(TagRafData, out var subEntry) )
		{
			throw new InvalidDataException("RAF without raw data description");
		}

		// The entry has type IFD, so read its offset by hand
		return reader.ReadIfdAt(reader.U32(subEntry.DataOffset));
	}

	private static ushort[] DecodePixels(byte[] data, long pixelOffset, long pixelSize, int width,
		int height, int bits, byte[] xTrans)
	{
		var samples = ( long ) width * height;
		if ( pixelSize == samples * 2 )
		{
			return ReadWords(data, ( int ) pixelOffset, samples);
		}

		if ( bits == 12 && pixelSize == samples * 3 / 2 )
		{
			return ReadPacked12(data, ( int ) pixelOffset, samples);
		}

		if ( !FujiCompressedDecoder.HasSignature(data, pixelOffset) )
		{
			throw new NotSupportedException("Unknown Fujifilm RAF pixel format");
		}

		var compressed = FujiCompressedDecoder.ReadHeader(data, pixelOffset);
		if ( compressed.RawWidth != width || compressed.RawHeight != height )
		{
			throw new InvalidDataException("Fuji compressed size does not match the header");
		}

		return FujiCompressedDecoder.Decode(data, pixelOffset, pixelSize, compressed, xTrans);
	}

	/// <summary>The camera's own crop (the area its JPEG covers) drops the sensor margins</summary>
	private static RawImage CropToImage(RawImage raw, Dictionary<int, byte[]> tags)
	{
		if ( !tags.TryGetValue(TagCropOrigin, out var origin) || origin.Length < 4 ||
			 !tags.TryGetValue(TagCropSize, out var size) || size.Length < 4 )
		{
			return raw;
		}

		int top = U16(origin, 0), left = U16(origin, 2), h = U16(size, 0), w = U16(size, 2);
		if ( !MosaicCrop.IsSmallerWindow(left, top, w, h, raw.Width, raw.Height) )
		{
			return raw;
		}

		var (mosaic, cfa) = MosaicCrop.Crop(raw.Mosaic, raw.Width, raw.CfaPattern, left, top, w, h);
		// Black is uniform here, so the per cell values stay valid after the pattern shift
		return new RawImage
		{
			Make = raw.Make,
			Model = raw.Model,
			Width = w,
			Height = h,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = raw.BlackLevel,
			WhiteLevel = raw.WhiteLevel,
			AsShotNeutral = raw.AsShotNeutral,
			Orientation = raw.Orientation
		};
	}

	private static double[] Uniform(double value, int period)
	{
		var result = new double[period * period];
		Array.Fill(result, value);
		return result;
	}

	private static double AverageBlack(uint[]? levels)
	{
		if ( levels == null )
		{
			return 0;
		}

		double sum = 0;
		foreach ( var l in levels )
		{
			sum += l;
		}

		return sum / Math.Max(1, levels.Length);
	}

	/// <summary>Green, red, blue gains as stored</summary>
	private static double[]? ReadNeutral(uint[]? grb)
	{
		if ( grb is not { Length: >= 3 } || grb[0] == 0 || grb[1] == 0 || grb[2] == 0 )
		{
			return null;
		}

		return [( double ) grb[0] / grb[1], 1, ( double ) grb[0] / grb[2]];
	}

	private static byte[] ReadCfa(Dictionary<int, byte[]> tags)
	{
		if ( tags.TryGetValue(TagXTransLayout, out var layout) && layout.Length >= 36 )
		{
			// Stored rotated by 180 degrees relative to the pixel order of the pixel data
			var pattern = new byte[36];
			for ( var i = 0; i < 36; i++ )
			{
				pattern[35 - i] = layout[i];
				if ( layout[i] > 2 )
				{
					throw new InvalidDataException("Bad X-Trans layout");
				}
			}

			return pattern;
		}

		return [0, 1, 1, 2];
	}

	/// <summary>
	///     Only the orientation is read from the preview JPEG's Exif block; no preview pixels
	///     are used.
	/// </summary>
	private static int ReadOrientation(byte[] data, long jpegOffset)
	{
		try
		{
			// FFD8 FFE1 <length> "Exif\0\0" <TIFF>
			var start = jpegOffset + 12;
			if ( jpegOffset <= 0 || start + 16 > data.Length || data[jpegOffset + 2] != 0xff ||
				 data[jpegOffset + 3] != 0xe1 )
			{
				return 1;
			}

			var length = Math.Min(( data[jpegOffset + 4] << 8 ) | data[jpegOffset + 5],
				data.Length - ( int ) start);
			var exif = new byte[Math.Max(0, length - 8)];
			Array.Copy(data, start, exif, 0, exif.Length);
			var ifds = new TiffReader(exif).ReadAllIfds();
			return ifds.Count == 0 ? 1 : ( int ) Math.Clamp(ifds[0].UInt(274, 1), 1, 8);
		}
		catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException
										 or ArgumentException )
		{
			return 1;
		}
	}

	/// <summary>Tag list of the RAF header: count, then (id, length, data), all big endian</summary>
	private static Dictionary<int, byte[]> ReadHeaderTags(byte[] data, long offset)
	{
		var tags = new Dictionary<int, byte[]>();
		if ( offset <= 0 || offset + 4 > data.Length )
		{
			return tags;
		}

		var count = U32(data, offset);
		var p = offset + 4;
		for ( var i = 0; i < count && p + 4 <= data.Length; i++ )
		{
			int id = U16(data, p), len = U16(data, p + 2);
			if ( p + 4 + len > data.Length )
			{
				break;
			}

			var payload = new byte[len];
			Array.Copy(data, p + 4, payload, 0, len);
			tags[id] = payload;
			p += 4 + len;
		}

		return tags;
	}

	private static ushort[] ReadWords(byte[] data, int offset, long samples)
	{
		var mosaic = new ushort[samples];
		for ( var i = 0; i < mosaic.Length; i++ )
		{
			mosaic[i] = ( ushort ) ( data[offset + ( i * 2 )] | ( data[offset + ( i * 2 ) + 1] << 8 ) );
		}

		return mosaic;
	}

	/// <summary>Two samples in three bytes, low bits first</summary>
	private static ushort[] ReadPacked12(byte[] data, int offset, long samples)
	{
		var mosaic = new ushort[samples];
		var p = offset;
		for ( var i = 0; i + 1 < mosaic.Length; i += 2, p += 3 )
		{
			mosaic[i] = ( ushort ) ( data[p] | ( ( data[p + 1] & 0xf ) << 8 ) );
			mosaic[i + 1] = ( ushort ) ( ( data[p + 1] >> 4 ) | ( data[p + 2] << 4 ) );
		}

		return mosaic;
	}

	private static uint U32(byte[] d, long o) =>
		( uint ) ( ( d[o] << 24 ) | ( d[o + 1] << 16 ) | ( d[o + 2] << 8 ) | d[o + 3] );

	private static int U16(byte[] d, long o) => ( d[o] << 8 ) | d[o + 1];
}
