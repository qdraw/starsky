using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using starsky.foundation.rawdecode.Codecs;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Sony ARW: ARW2 (curve compressed 8 bit blocks), uncompressed 16 bit and tiled lossless
///     JPEG. The old ARW1 Huffman variant (A100, A300, A330, A350) is not supported.
/// </summary>
internal static class ArwDecoder
{
	private const ushort TagSonyCurve = 0x7010;
	private const ushort TagDngPrivateData = 50740;
	private const ushort Sr2Offset = 0x7200;
	private const ushort Sr2Length = 0x7201;
	private const ushort Sr2Key = 0x7221;
	private const ushort Sr2WbGrbg = 0x7303;
	private const ushort Sr2BlackLevel = 0x7310;
	private const ushort Sr2WbRggb = 0x7313;
	private const ushort Sr2WhiteLevel = 0x787f;

	public static bool IsArw(byte[] data)
	{
		try
		{
			var tiff = new TiffReader(data);
			var ifds = tiff.ReadAllIfds();
			return ifds.Count > 0 && ( ifds[0].Ascii(271)?.StartsWith("SONY",
				StringComparison.OrdinalIgnoreCase) ?? false );
		}
		catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
		{
			return false;
		}
	}

	private static ushort[] Unpack(TiffReader tiff, TiffIfd ifd0, TiffIfd raw, int width,
		int height, int bits)
	{
		var stripBytes = raw.UInt(279, 0);
		switch ( raw.UInt(259, 1) )
		{
			case 1:
				// Sony stores 14 bit data in 16 bit little endian words
				return DngDecoder.Unpack(tiff, raw, width, height, 16);
			case 7:
				return DngDecoder.Unpack(tiff, raw, width, height, bits);
			case 32767 when stripBytes == (long) width * height:
				return DecodeArw2(tiff, ifd0, raw, width, height);
			case 32767 when stripBytes == (long) width * height * 2:
				return DngDecoder.Unpack(tiff, raw, width, height, 16, 1);
			default:
				throw new NotSupportedException(
					"This Sony ARW variant (ARW1: A100, A300, A330, A350) is not supported");
		}
	}

	/// <summary>Sony stores the level in the units of the 14 bit data</summary>
	private static double[] ReadBlack(Dictionary<ushort, ushort[]> sr2)
	{
		var black = new double[4];
		if ( sr2.TryGetValue(Sr2BlackLevel, out var bl) && bl.Length >= 4 )
		{
			for ( var i = 0; i < 4; i++ )
			{
				black[i] = bl[i];
			}
		}

		return black;
	}

	private static double[]? ReadNeutral(Dictionary<ushort, ushort[]> sr2)
	{
		if ( sr2.TryGetValue(Sr2WbRggb, out var wb) && wb.Length >= 4 )
		{
			return NeutralFromGains(wb[0], ( wb[1] + wb[2] ) / 2.0, wb[3]);
		}

		if ( sr2.TryGetValue(Sr2WbGrbg, out var wb2) && wb2.Length >= 4 )
		{
			return NeutralFromGains(wb2[1], ( wb2[0] + wb2[3] ) / 2.0, wb2[2]);
		}

		return null;
	}

	public static RawImage Decode(byte[] data)
	{
		var tiff = new TiffReader(data);
		var ifds = tiff.ReadAllIfds();
		var raw = ifds.Where(i => i.UInt(262, 0) == 32803)
					  .OrderByDescending(i => (long) i.UInt(256, 0) * i.UInt(257, 0))
					  .FirstOrDefault() ??
				  throw new NotSupportedException("No CFA image in Sony file");
		var width = (int) raw.UInt(256, 0);
		var height = (int) raw.UInt(257, 0);
		if ( width <= 0 || height <= 0 || (long) width * height > 1L << 30 )
		{
			throw new InvalidDataException("Implausible raw dimensions");
		}

		var bits = (int) raw.UInt(258, 14);
		var mosaic = Unpack(tiff, ifds[0], raw, width, height, bits);

		var cfa = new byte[] { 0, 1, 1, 2 };
		var sr2 = ReadSr2(tiff, ifds[0]);
		var black = ReadBlack(sr2);
		var neutral = ReadNeutral(sr2);

		var crop = ReadCrop(raw, ifds[0], width, height);
		if ( crop != null )
		{
			var ( cl, ct, cw, ch ) = crop.Value;
			black = MosaicCrop.ReorderBlack(black, cl, ct);
			( mosaic, cfa ) = MosaicCrop.Crop(mosaic, width, cfa, cl, ct, cw, ch);
			( width, height ) = ( cw, ch );
		}

		return new RawImage
		{
			Make = ifds[0].Ascii(271) ?? "SONY",
			Model = ifds[0].Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = black,
			WhiteLevel = sr2.TryGetValue(Sr2WhiteLevel, out var wl) && wl.Length > 0 && wl[0] > 1000
				? wl[0]
				: ( 1 << Math.Min(bits, 14) ) - 1,
			AsShotNeutral = neutral,
			Orientation = (int) Math.Clamp(ifds[0].UInt(274, 1), 1, 8)
		};
	}

	private static double[]? NeutralFromGains(double r, double g, double b) =>
		r <= 0 || g <= 0 || b <= 0 ? null : [g / r, 1, g / b];

	private static ushort[] DecodeArw2(TiffReader tiff, TiffIfd ifd0, TiffIfd raw, int width,
		int height)
	{
		var curveTag = ifd0.UInts(TagSonyCurve) ?? raw.UInts(TagSonyCurve);
		if ( curveTag is not { Length: >= 4 } )
		{
			throw new InvalidDataException("ARW2 without tone curve");
		}

		var offset = (int) raw.UInt(273, 0);
		var length = (int) raw.UInt(279, 0);
		if ( offset <= 0 || (long) offset + length > tiff.Data.Length )
		{
			throw new InvalidDataException("ARW2 strip outside file");
		}

		return SonyArw2Decoder.Decode(tiff.Data, offset, length, width, height,
			SonyArw2Decoder.BuildCurve(curveTag));
	}

	private static ( int left, int top, int width, int height )? ReadCrop(TiffIfd raw, TiffIfd ifd0,
		int width, int height)
	{
		var origin = raw.Doubles(50719) ?? ifd0.Doubles(50719);
		var size = raw.Doubles(50720) ?? ifd0.Doubles(50720);
		if ( origin is not { Length: 2 } || size is not { Length: 2 } )
		{
			return null;
		}

		int x = (int) origin[0], y = (int) origin[1], w = (int) size[0], h = (int) size[1];
		if ( x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height ||
			 ( w == width && h == height ) )
		{
			return null;
		}

		return ( x, y, w, h );
	}

	private static void ReadSr2Entries(byte[] block, uint offset, int count,
		Dictionary<ushort, ushort[]> result)
	{
		for ( var i = 0; i < count; i++ )
		{
			var p = 2 + ( i * 12 );
			var tag = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(p, 2));
			var type = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(p + 2, 2));
			var n = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(p + 4, 4));
			// SHORT (3) or SSHORT (8): Sony uses signed shorts for the white balance gains
			if ( type is not ( 3 or 8 ) || n is 0 or > 64 )
			{
				continue;
			}

			// Offsets inside the decrypted block are absolute file offsets
			var at = n * 2 <= 4
				? p + 8
				: (long) BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(p + 8, 4)) - offset;
			if ( at < 0 || at + ( n * 2 ) > block.Length )
			{
				continue;
			}

			var values = new ushort[n];
			for ( var k = 0; k < n; k++ )
			{
				values[k] = BinaryPrimitives.ReadUInt16LittleEndian(
					block.AsSpan((int) at + ( k * 2 ), 2));
			}

			result[tag] = values;
		}
	}

	/// <summary>
	///     Decrypts the SR2 sub IFD (black level, white balance). Any inconsistency yields an empty
	///     result so the file still decodes, only with estimated white balance.
	/// </summary>
	private static Dictionary<ushort, ushort[]> ReadSr2(TiffReader tiff, TiffIfd ifd0)
	{
		var result = new Dictionary<ushort, ushort[]>();
		try
		{
			if ( !ifd0.Entries.TryGetValue(TagDngPrivateData, out var privateEntry) )
			{
				return result;
			}

			// Declared as 4 inline bytes, but the value is the offset of the SR2 private IFD
			var inner = tiff.ReadIfdAt(privateEntry.Count == 4
				? tiff.U32(privateEntry.DataOffset)
				: privateEntry.DataOffset);
			var offset = inner.UInt(Sr2Offset, 0);
			var length = inner.UInt(Sr2Length, 0);
			// The key is 4 undefined bytes, read as one little endian word
			var key = inner.Entries.TryGetValue(Sr2Key, out var keyEntry)
				? tiff.U32(keyEntry.DataOffset)
				: 0;
			if ( offset == 0 || length < 8 || length > 1 << 20 || offset + length > tiff.Data.Length )
			{
				return result;
			}

			var block = new byte[length];
			Array.Copy(tiff.Data, offset, block, 0, length);
			SonyCipher.Apply(block, 0, (int) length & ~3, key);

			var count = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(0, 2));
			if ( count is 0 or > 400 || 2 + ( count * 12 ) > block.Length )
			{
				return result;
			}

			ReadSr2Entries(block, offset, count, result);
		}
		catch ( Exception e ) when ( e is InvalidDataException or ArgumentOutOfRangeException )
		{
			result.Clear();
		}

		return result;
	}
}
