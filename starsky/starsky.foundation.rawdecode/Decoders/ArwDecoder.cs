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
///     Sony ARW: ARW2 (curve compressed 8 bit blocks), ARW1 (Huffman, A100 to A390), uncompressed 16 bit and
///     tiled lossless JPEG.
/// </summary>
internal static class ArwDecoder
{
	private const string A100Model = "DSLR-A100";
	private const int A100Width = 3881;
	private const int A100StoredHeight = 2608;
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
			// only the first IFD: on the A100 tag 330 is not a list of IFDs
			return tiff.ReadIfdAt(tiff.U32(4)).Ascii(271)?.StartsWith("SONY",
				StringComparison.OrdinalIgnoreCase) ?? false;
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
			case 32767 when stripBytes == ( long ) width * height:
				return DecodeArw2(tiff, ifd0, raw, width, height);
			case 32767 when stripBytes == ( long ) width * height * 2:
				return DngDecoder.Unpack(tiff, raw, width, height, 16, 1);
			case 32767:
				return DecodeArw1(tiff, raw, width, height);
			default:
				throw new NotSupportedException($"Sony ARW compression {raw.UInt(259, 1)} is not supported");
		}
	}

	/// <summary>The stored image is eight rows taller than the one that is used</summary>
	private static ushort[] DecodeArw1(TiffReader tiff, TiffIfd raw, int width, int height) =>
		SonyArw1Decoder.Decode(tiff.Data, ( int ) raw.UInt(273, 0), width, height + 8, height);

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

	/// <summary>
	///     The A100 has no raw IFD: tag 330 holds the offset of the data itself, and the size of
	///     the stored image is not written anywhere in the file.
	/// </summary>
	private static RawImage DecodeA100(TiffReader tiff, TiffIfd ifd0)
	{
		var sr2 = ReadSr2(tiff, ifd0);
		var mosaic = SonyArw1Decoder.Decode(tiff.Data, ( int ) ifd0.UInt(330, 0),
			A100Width, A100StoredHeight, A100StoredHeight - 1);
		var neutral = ReadNeutral(sr2) ?? ReadA100Neutral(tiff);
		return new RawImage
		{
			Make = ifd0.Ascii(271) ?? "SONY",
			Model = A100Model,
			Width = A100Width,
			Height = A100StoredHeight - 1,
			Mosaic = mosaic,
			// the extra column shifts the pattern by one: GRBG
			CfaPattern = [1, 0, 2, 1],
			BlackLevel = ReadBlack(sr2),
			WhiteLevel = 4095,
			AsShotNeutral = neutral,
			Orientation = ( int ) Math.Clamp(ifd0.UInt(274, 1), 1, 8)
		};
	}

	/// <summary>
	///     The A100 embeds the segments of a Minolta MRW header (PRD, then WBG with the gains as
	///     R, G, G, B), here in the byte order of the file, in the first tens of kilobytes of the file.
	/// </summary>
	private static double[]? ReadA100Neutral(TiffReader tiff)
	{
		var data = tiff.Data;
		var limit = Math.Min(data.Length, 131072);
		var start = data.AsSpan(0, limit).IndexOf("\0PRD"u8);
		for ( var p = start; start >= 0 && p + 8 <= limit; )
		{
			var length = tiff.U32(p + 4);
			if ( data[p + 1] == 'W' && data[p + 2] == 'B' && data[p + 3] == 'G' && length >= 12 &&
				 p + 8 + 12 <= limit )
			{
				return NeutralFromGains(tiff.U16(p + 12), tiff.U16(p + 14), tiff.U16(p + 18));
			}

			if ( length > limit )
			{
				return null;
			}

			p += 8 + ( int ) length;
		}

		return null;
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
		var first = tiff.ReadIfdAt(tiff.U32(4));
		if ( first.Ascii(272) == A100Model )
		{
			return DecodeA100(tiff, first);
		}

		var ifds = tiff.ReadAllIfds();
		var raw = ifds.Where(i => i.UInt(262, 0) == 32803)
			.OrderByDescending(i => ( long ) i.UInt(256, 0) * i.UInt(257, 0))
			.FirstOrDefault();
		if ( raw == null )
		{
			return DecodeSraw(tiff, ifds);
		}

		var width = ( int ) raw.UInt(256, 0);
		var height = ( int ) raw.UInt(257, 0);
		RawLimits.CheckImage(width, height, 1, tiff.Data.Length);

		var bits = ( int ) raw.UInt(258, 14);
		var arw1 = raw.UInt(259, 1) == 32767 && raw.UInt(279, 0) != ( long ) width * height &&
				   raw.UInt(279, 0) != ( long ) width * height * 2;
		var mosaic = Unpack(tiff, ifds[0], raw, width, height, bits);

		var cfa = new byte[] { 0, 1, 1, 2 };
		var sr2 = ReadSr2(tiff, ifds[0]);
		var black = ReadBlack(sr2);
		var neutral = ReadNeutral(sr2);

		// LibRaw: ARW2 and uncompressed Sony data are always 14 bit, whatever BitsPerSample says
		var bytes = raw.UInt(279, 0);
		var arw2 = !arw1 && raw.UInt(259, 1) == 32767 && bytes == ( long ) width * height;
		var levelBits = !arw1 && raw.UInt(259, 1) == 32767 &&
						( bytes == ( long ) width * height || bytes == ( long ) width * height * 2 )
			? 14
			: bits;
		if ( width > 3888 && black.All(b => b == 0) )
		{
			// Sensor black when the SR2 block has none: 512 for ARW2, else 128 << (bits - 12)
			var fallback = arw2 ? 512 : 128 << Math.Clamp(levelBits - 12, 0, 4);
			Array.Fill(black, fallback);
		}

		var crop = ReadCrop(raw, ifds[0], width, height);
		if ( crop != null )
		{
			var (cl, ct, cw, ch) = crop.Value;
			black = MosaicCrop.ReorderBlack(black, cl, ct);
			(mosaic, cfa) = MosaicCrop.Crop(mosaic, width, cfa, cl, ct, cw, ch);
			(width, height) = (cw, ch);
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
			// ARW1 stays in its own 12 bit range, the SR2 level is for the 14 bit models
			WhiteLevel = !arw1 && sr2.TryGetValue(Sr2WhiteLevel, out var wl) && wl.Length > 0 && wl[0] > 1000
				? wl[0]
				: ( 1 << Math.Min(levelBits, 14) ) - 1,
			AsShotNeutral = neutral,
			Orientation = ( int ) Math.Clamp(ifds[0].UInt(274, 1), 1, 8)
		};
	}

	/// <summary>
	///     "Lossless compression S" (and M): no mosaic but tiles of lossless JPEG in YCbCr, with
	///     the chroma at half the width. The camera already applied the white balance.
	/// </summary>
	private static RawImage DecodeSraw(TiffReader tiff, List<TiffIfd> ifds)
	{
		var raw = ifds.Where(i => i.UInt(262, 0) == 6 && i.UInt(277, 1) == 3 && i.UInt(259, 1) == 7 &&
								  i.Has(324))
					  .OrderByDescending(i => ( long ) i.UInt(256, 0) * i.UInt(257, 0))
					  .FirstOrDefault() ??
				  throw new NotSupportedException("No CFA image in Sony file");
		var width = ( int ) raw.UInt(256, 0);
		var height = ( int ) raw.UInt(257, 0);
		RawLimits.CheckImage(width, height, 1, tiff.Data.Length);

		var mosaic = DecodeSrawTiles(tiff, raw, width, height);
		var crop = ReadCrop(raw, ifds[0], width, height);
		return new RawImage
		{
			Make = ifds[0].Ascii(271) ?? "SONY",
			Model = ifds[0].Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			IsDemosaiced = true,
			CfaPattern = [0, 1, 1, 2],
			// Same levels as Adobe's DNG of this mode; the samples are 15 bit with some headroom
			BlackLevel = [1024, 1024, 1024],
			WhiteLevel = 15360,
			// The camera already applied the white balance to these samples
			AsShotNeutral = null,
			Orientation = ( int ) Math.Clamp(ifds[0].UInt(274, 1), 1, 8),
			DefaultCrop = crop == null ? null : [crop.Value.left, crop.Value.top, crop.Value.width, crop.Value.height]
		};
	}

	private const int SrawChromaCentre = 16384;

	private static ushort[] DecodeSrawTiles(TiffReader tiff, TiffIfd raw, int width, int height)
	{
		var tileWidth = ( int ) raw.UInt(322, 0);
		var tileHeight = ( int ) raw.UInt(323, 0);
		var offsets = raw.UInts(324);
		var counts = raw.UInts(325);
		if ( tileWidth <= 0 || tileHeight <= 0 || offsets == null || counts == null ||
			 offsets.Length != counts.Length )
		{
			throw new InvalidDataException("Sony sRAW without tiles");
		}

		var across = ( width + tileWidth - 1 ) / tileWidth;
		if ( ( long ) across * ( ( height + tileHeight - 1 ) / tileHeight ) != offsets.Length )
		{
			throw new InvalidDataException("Tile count does not match image size");
		}

		var result = new ushort[width * height * 3];
		for ( var i = 0; i < offsets.Length; i++ )
		{
			if ( ( long ) offsets[i] + counts[i] > tiff.Data.Length )
			{
				throw new InvalidDataException("Block outside file");
			}

			var jpeg = LosslessJpegDecoder.Decode(tiff.Data, ( int ) offsets[i], ( int ) counts[i]);
			if ( jpeg.Components != 4 || jpeg.Subsampling != 1 )
			{
				throw new NotSupportedException("Unexpected Sony sRAW layout");
			}

			PlaceSrawTile(jpeg, result, width, height, i % across * tileWidth, i / across * tileHeight);
		}

		return result;
	}

	/// <summary>Per two pixels the JPEG holds Y, Y, Cb, Cr; the chroma of the pixel in between is interpolated</summary>
	private static void PlaceSrawTile(LosslessJpegDecoder.Result jpeg, ushort[] rgb, int width,
		int height, int x0, int y0)
	{
		var units = jpeg.FrameWidth;
		for ( var row = 0; row < jpeg.Height && y0 + row < height; row++ )
		{
			RawDeadline.Check();
			for ( var x = 0; x < units * 2 && x0 + x < width; x++ )
			{
				var u = x >> 1;
				var s = ( ( row * units ) + u ) * 4;
				var luma = jpeg.Samples[s + ( x & 1 )];
				int cb = jpeg.Samples[s + 2];
				int cr = jpeg.Samples[s + 3];
				if ( ( x & 1 ) == 1 && u + 1 < units )
				{
					cb = ( cb + jpeg.Samples[s + 6] + 1 ) >> 1;
					cr = ( cr + jpeg.Samples[s + 7] + 1 ) >> 1;
				}

				cb -= SrawChromaCentre;
				cr -= SrawChromaCentre;
				var o = ( ( ( y0 + row ) * width ) + x0 + x ) * 3;
				rgb[o] = Clip(luma + cr);
				rgb[o + 1] = Clip(luma + ( ( ( -778 * cb ) - ( cr << 11 ) ) >> 12 ));
				rgb[o + 2] = Clip(luma + cb);
			}
		}
	}

	private static ushort Clip(int value) => ( ushort ) Math.Clamp(value, 0, 32767);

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

		var offset = ( int ) raw.UInt(273, 0);
		var length = ( int ) raw.UInt(279, 0);
		if ( offset <= 0 || ( long ) offset + length > tiff.Data.Length )
		{
			throw new InvalidDataException("ARW2 strip outside file");
		}

		return SonyArw2Decoder.Decode(tiff.Data, offset, length, width, height,
			SonyArw2Decoder.BuildCurve(curveTag));
	}

	private static (int left, int top, int width, int height)? ReadCrop(TiffIfd raw, TiffIfd ifd0,
		int width, int height)
	{
		var origin = raw.Doubles(50719) ?? ifd0.Doubles(50719);
		var size = raw.Doubles(50720) ?? ifd0.Doubles(50720);
		if ( origin is not { Length: 2 } || size is not { Length: 2 } )
		{
			return null;
		}

		int x = ( int ) origin[0], y = ( int ) origin[1], w = ( int ) size[0], h = ( int ) size[1];
		if ( !MosaicCrop.IsSmallerWindow(x, y, w, h, width, height) )
		{
			return null;
		}

		return (x, y, w, h);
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
				: ( long ) BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(p + 8, 4)) - offset;
			if ( at < 0 || at + ( n * 2 ) > block.Length )
			{
				continue;
			}

			var values = new ushort[n];
			for ( var k = 0; k < n; k++ )
			{
				values[k] = BinaryPrimitives.ReadUInt16LittleEndian(
					block.AsSpan(( int ) at + ( k * 2 ), 2));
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
			SonyCipher.Apply(block, 0, ( int ) length & ~3, key);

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
