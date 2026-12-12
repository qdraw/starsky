using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using starsky.foundation.rawdecode.Codecs;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Adobe DNG with a single-plane CFA raw IFD. Compression: none, lossless JPEG, deflate.
///     Linear (3 plane) DNG such as ProRAW is not supported yet.
/// </summary>
internal static class DngDecoder
{
	private const ushort TagImageWidth = 256;
	private const ushort TagImageLength = 257;
	private const ushort TagBitsPerSample = 258;
	private const ushort TagCompression = 259;
	private const ushort TagPhotometric = 262;
	private const ushort TagStripOffsets = 273;
	private const ushort TagSamplesPerPixel = 277;
	private const ushort TagRowsPerStrip = 278;
	private const ushort TagStripByteCounts = 279;
	private const ushort TagPredictor = 317;
	private const ushort TagSampleFormat = 339;
	private const ushort TagLinearizationTable = 50712;
	private const ushort TagTileWidth = 322;
	private const ushort TagTileLength = 323;
	private const ushort TagTileOffsets = 324;
	private const ushort TagTileByteCounts = 325;
	private const ushort TagCfaRepeatPatternDim = 33421;
	private const ushort TagCfaPattern = 33422;
	private const ushort TagDngVersion = 50706;
	private const ushort TagBlackLevelRepeatDim = 50713;
	private const ushort TagBlackLevel = 50714;
	private const ushort TagWhiteLevel = 50717;
	private const ushort TagColorMatrix1 = 50721;
	private const ushort TagColorMatrix2 = 50722;
	private const ushort TagAsShotNeutral = 50728;
	private const ushort TagOrientation = 274;
	private const ushort TagDefaultCropOrigin = 50719;
	private const ushort TagDefaultCropSize = 50720;
	private const ushort TagBaselineExposure = 50730;
	private const ushort TagAsShotWhiteXy = 50729;
	private const ushort TagCalibrationIlluminant2 = 50779;
	private const ushort TagActiveArea = 50829;
	private const uint PhotometricCfa = 32803;
	private const uint IlluminantD65 = 21;

	public static bool IsDng(byte[] data)
	{
		try
		{
			var ifds = new TiffReader(data).ReadAllIfds();
			return ifds.Count > 0 && ifds[0].Has(TagDngVersion);
		}
		catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
		{
			return false;
		}
	}

	public static RawImage Decode(byte[] data)
	{
		var tiff = new TiffReader(data);
		var ifds = tiff.ReadAllIfds();
		if ( ifds.Count == 0 || !ifds[0].Has(TagDngVersion) )
		{
			throw new NotSupportedException("Not a DNG file");
		}

		var raw = PickRawIfd(ifds);
		var width = (int) raw.UInt(TagImageWidth, 0);
		var height = (int) raw.UInt(TagImageLength, 0);
		if ( width <= 0 || height <= 0 || (long) width * height > 1L << 30 )
		{
			throw new InvalidDataException("Implausible raw dimensions");
		}

		var bits = (int) raw.UInt(TagBitsPerSample, 16);
		var mosaic = Unpack(tiff, raw, width, height, bits);
		ApplyLinearizationTable(raw, mosaic);

		var dim = raw.UInts(TagCfaRepeatPatternDim);
		var pattern = raw.UInts(TagCfaPattern);
		if ( dim is not { Length: 2 } || dim[0] != 2 || dim[1] != 2 || pattern is not { Length: 4 } )
		{
			throw new NotSupportedException("Only 2x2 Bayer CFA patterns are supported");
		}

		var cfa = new byte[4];
		for ( var i = 0; i < 4; i++ )
		{
			cfa[i] = (byte) pattern[i];
			if ( cfa[i] > 2 )
			{
				throw new NotSupportedException("Unsupported CFA colour");
			}
		}

		var white = raw.Doubles(TagWhiteLevel) is { Length: > 0 } w ? w[0] : ( 1 << bits ) - 1.0;
		var black = ReadBlackLevel(raw);
		( mosaic, width, height, cfa ) = CropActiveArea(raw, mosaic, width, height, cfa);

		var neutral = raw.Doubles(TagAsShotNeutral);
		var matrixTag = raw.Has(TagColorMatrix2) &&
						ifds[0].UInt(TagCalibrationIlluminant2, 0) == IlluminantD65
			? TagColorMatrix2
			: TagColorMatrix1;
		var matrix = raw.Doubles(matrixTag) ?? ifds[0].Doubles(matrixTag);
		neutral ??= ifds[0].Doubles(TagAsShotNeutral);
		neutral ??= NeutralFromWhiteXy(ifds[0].Doubles(TagAsShotWhiteXy), matrix);

		return new RawImage
		{
			Make = ifds[0].Ascii(271) ?? string.Empty,
			Model = ifds[0].Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = black,
			WhiteLevel = white,
			AsShotNeutral = neutral is { Length: 3 } ? neutral : null,
			ColorMatrix = matrix is { Length: 9 } ? matrix : null,
			Orientation = ReadOrientation(ifds[0]),
			BaselineExposure = Math.Clamp(
				( raw.Doubles(TagBaselineExposure) ?? ifds[0].Doubles(TagBaselineExposure) )
				?.FirstOrDefault() ?? 0, -10, 10),
			DefaultCrop = ReadDefaultCrop(raw, ifds[0], width, height)
		};
	}

	private static int ReadOrientation(TiffIfd ifd0)
	{
		var value = (int) ifd0.UInt(TagOrientation, 1);
		return value is >= 1 and <= 8 ? value : 1;
	}

	/// <summary>Crop is relative to the active area, which is what the mosaic already is</summary>
	private static int[]? ReadDefaultCrop(TiffIfd raw, TiffIfd ifd0, int width, int height)
	{
		var origin = raw.Doubles(TagDefaultCropOrigin) ?? ifd0.Doubles(TagDefaultCropOrigin);
		var size = raw.Doubles(TagDefaultCropSize) ?? ifd0.Doubles(TagDefaultCropSize);
		if ( origin is not { Length: 2 } || size is not { Length: 2 } )
		{
			return null;
		}

		int x = (int) Math.Round(origin[0]), y = (int) Math.Round(origin[1]);
		int w = (int) Math.Round(size[0]), h = (int) Math.Round(size[1]);
		if ( x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height ||
			 ( w == width && h == height ) )
		{
			return null;
		}

		return [x, y, w, h];
	}

	/// <summary>Some writers (Pixel) only store the white point; camera neutral = ColorMatrix * XYZ</summary>
	private static double[]? NeutralFromWhiteXy(double[]? xy, double[]? matrix)
	{
		if ( xy is not { Length: 2 } || xy[1] <= 0 || matrix is not { Length: 9 } )
		{
			return null;
		}

		var x = xy[0] / xy[1];
		var z = ( 1 - xy[0] - xy[1] ) / xy[1];
		return
		[
			( matrix[0] * x ) + matrix[1] + ( matrix[2] * z ),
			( matrix[3] * x ) + matrix[4] + ( matrix[5] * z ),
			( matrix[6] * x ) + matrix[7] + ( matrix[8] * z )
		];
	}

	private static TiffIfd PickRawIfd(List<TiffIfd> ifds)
	{
		TiffIfd? best = null;
		long bestArea = -1;
		foreach ( var ifd in ifds )
		{
			if ( ifd.UInt(TagPhotometric, 0) != PhotometricCfa )
			{
				continue;
			}

			var area = (long) ifd.UInt(TagImageWidth, 0) * ifd.UInt(TagImageLength, 0);
			if ( area > bestArea )
			{
				best = ifd;
				bestArea = area;
			}
		}

		return best ?? throw new NotSupportedException(
			"No CFA raw image in DNG (linear DNG is not supported yet)");
	}

	private static double[] ReadBlackLevel(TiffIfd raw)
	{
		var values = raw.Doubles(TagBlackLevel);
		var dim = raw.UInts(TagBlackLevelRepeatDim);
		var result = new double[4];
		if ( values is not { Length: > 0 } )
		{
			return result;
		}

		if ( dim is { Length: 2 } && dim[0] == 2 && dim[1] == 2 && values.Length >= 4 )
		{
			Array.Copy(values, result, 4);
			return result;
		}

		var sum = 0.0;
		foreach ( var v in values )
		{
			sum += v;
		}

		Array.Fill(result, sum / values.Length);
		return result;
	}

	private static (ushort[] mosaic, int width, int height, byte[] cfa) CropActiveArea(
		TiffIfd raw, ushort[] mosaic, int width, int height, byte[] cfa)
	{
		var area = raw.UInts(TagActiveArea);
		if ( area is not { Length: 4 } )
		{
			return ( mosaic, width, height, cfa );
		}

		int top = (int) area[0], left = (int) area[1], bottom = (int) area[2],
			right = (int) area[3];
		if ( top < 0 || left < 0 || bottom > height || right > width || bottom <= top ||
			 right <= left || ( top == 0 && left == 0 && bottom == height && right == width ) )
		{
			return ( mosaic, width, height, cfa );
		}

		var newWidth = right - left;
		var newHeight = bottom - top;
		var ( cropped, shifted ) =
			MosaicCrop.Crop(mosaic, width, cfa, left, top, newWidth, newHeight);
		return ( cropped, newWidth, newHeight, shifted );
	}

	/// <param name="compressionOverride">For vendors that label plain 16 bit words with their own compression id</param>
	internal static ushort[] Unpack(TiffReader tiff, TiffIfd raw, int width, int height, int bits,
		uint? compressionOverride = null)
	{
		if ( raw.UInt(TagSamplesPerPixel, 1) != 1 )
		{
			throw new NotSupportedException("Only single sample per pixel CFA is supported");
		}

		if ( raw.UInt(TagSampleFormat, 1) != 1 )
		{
			throw new NotSupportedException("Floating point or signed samples are not supported");
		}

		var tiled = raw.Has(TagTileWidth) && raw.Has(TagTileOffsets);
		var offsets = ( tiled ? raw.UInts(TagTileOffsets) : raw.UInts(TagStripOffsets) ) ??
					  throw new InvalidDataException("No strip or tile offsets");
		var counts = ( tiled ? raw.UInts(TagTileByteCounts) : raw.UInts(TagStripByteCounts) ) ??
					 throw new InvalidDataException("No strip or tile byte counts");
		if ( offsets.Length != counts.Length || offsets.Length == 0 )
		{
			throw new InvalidDataException("Strip offsets and byte counts do not match");
		}

		var (blockWidth, blockHeight) = ReadBlockSize(raw, tiled, width, height);
		var across = ( width + blockWidth - 1 ) / blockWidth;
		var down = ( height + blockHeight - 1 ) / blockHeight;
		if ( (long) across * down != offsets.Length )
		{
			throw new InvalidDataException("Tile or strip count does not match image size");
		}

		var codec = new BlockCodec(compressionOverride ?? raw.UInt(TagCompression, 1), raw.UInt(TagPredictor, 1), bits);
		var mosaic = new ushort[width * height];
		for ( var i = 0; i < offsets.Length; i++ )
		{
			if ( (long) offsets[i] + counts[i] > tiff.Data.Length )
			{
				throw new InvalidDataException("Block outside file");
			}

			var x0 = i % across * blockWidth;
			var y0 = i / across * blockHeight;
			// The last strip is shorter; tiles are always stored in full
			var storedRows = tiled ? blockHeight : Math.Min(blockHeight, height - y0);
			var block = DecodeBlock(tiff, codec, (int) offsets[i], (int) counts[i],
				new BlockSize(blockWidth, blockHeight, storedRows));
			var copyWidth = Math.Min(blockWidth, width - x0);
			var copyHeight = Math.Min(blockHeight, height - y0);
			for ( var y = 0; y < copyHeight; y++ )
			{
				Array.Copy(block, y * blockWidth, mosaic, ( ( y0 + y ) * width ) + x0, copyWidth);
			}
		}

		return mosaic;
	}

	private static (int Width, int Height) ReadBlockSize(TiffIfd raw, bool tiled, int width,
		int height)
	{
		var blockWidth = tiled ? (int) raw.UInt(TagTileWidth, 0) : width;
		var blockHeight = tiled
			? (int) raw.UInt(TagTileLength, 0)
			: (int) Math.Min(raw.UInt(TagRowsPerStrip, (uint) height), (uint) height);
		if ( blockWidth <= 0 || blockHeight <= 0 )
		{
			throw new InvalidDataException("Bad tile or strip size");
		}

		return ( blockWidth, blockHeight );
	}

	private readonly record struct BlockSize(int Width, int Height, int StoredRows);

	private readonly record struct BlockCodec(uint Compression, uint Predictor, int Bits);

	private static ushort[] DecodeBlock(TiffReader tiff, BlockCodec codec, int offset, int count,
		BlockSize size)
	{
		var predictorStride = codec.Predictor switch
		{
			1 => 0,
			2 => 1,
			34892 => 2,
			34893 => 4,
			_ => throw new NotSupportedException(
				$"DNG predictor {codec.Predictor} is not supported")
		};
		if ( predictorStride > 0 && codec.Bits != 16 )
		{
			throw new NotSupportedException("Horizontal predictor is only supported for 16-bit");
		}

		switch ( codec.Compression )
		{
			case 1:
				return ReadPacked(tiff.Data, offset, count, codec.Bits, size.Width, size.Height,
					size.StoredRows, tiff.Little);
			case 7:
				return DecodeLosslessJpegBlock(tiff, offset, count, size);
			case 8:
			case 32946:
				var bytes = Inflate(tiff.Data, offset, count, size);
				if ( predictorStride > 0 )
				{
					ApplyHorizontalPredictor16(bytes, size.Width, predictorStride, tiff.Little);
				}

				return ReadPacked(bytes, 0, bytes.Length, codec.Bits, size.Width, size.Height,
					size.StoredRows, tiff.Little);
			default:
				throw new NotSupportedException(
					$"DNG compression {codec.Compression} is not supported");
		}
	}

	private static ushort[] DecodeLosslessJpegBlock(TiffReader tiff, int offset, int count,
		BlockSize size)
	{
		var jpeg = LosslessJpegDecoder.Decode(tiff.Data, offset, count);
		if ( jpeg.Components == 4 && jpeg.FrameWidth * 2 == size.Width &&
			 jpeg.Height * 2 == size.Height )
		{
			return InterleaveQuads(jpeg, size.Width);
		}

		var rowSamples = jpeg.FrameWidth * jpeg.Components;
		var block = new ushort[size.Width * size.Height];
		for ( var y = 0; y < Math.Min(jpeg.Height, size.Height); y++ )
		{
			Array.Copy(jpeg.Samples, y * rowSamples, block, y * size.Width,
				Math.Min(rowSamples, size.Width));
		}

		return block;
	}

	private static byte[] Inflate(byte[] data, int offset, int count, BlockSize size)
	{
		using var input = new MemoryStream(data, offset, count);
		using var zlib = new ZLibStream(input, CompressionMode.Decompress);
		using var output = new MemoryStream();
		// Bound output so a hostile stream cannot exhaust memory
		var limit = ( (long) size.Width * size.Height * 4 ) + 1024;
		var buffer = new byte[81920];
		int read;
		while ( ( read = zlib.Read(buffer, 0, buffer.Length) ) > 0 )
		{
			output.Write(buffer, 0, read);
			if ( output.Length > limit )
			{
				throw new InvalidDataException("Deflate output too large");
			}
		}

		return output.ToArray();
	}

	/// <summary>
	///     Four component frames of half the tile size (Sony lossless): component k of pixel (x, y)
	///     is sensor pixel (2x + k % 2, 2y + k / 2)
	/// </summary>
	private static ushort[] InterleaveQuads(LosslessJpegDecoder.Result jpeg, int blockWidth)
	{
		var block = new ushort[blockWidth * jpeg.Height * 2];
		for ( var y = 0; y < jpeg.Height; y++ )
		{
			for ( var x = 0; x < jpeg.FrameWidth; x++ )
			{
				var s = ( ( y * jpeg.FrameWidth ) + x ) * 4;
				var o = ( y * 2 * blockWidth ) + ( x * 2 );
				block[o] = jpeg.Samples[s];
				block[o + 1] = jpeg.Samples[s + 1];
				block[o + blockWidth] = jpeg.Samples[s + 2];
				block[o + blockWidth + 1] = jpeg.Samples[s + 3];
			}
		}

		return block;
	}

	private static void ApplyHorizontalPredictor16(byte[] bytes, int width, int stride,
		bool little)
	{
		var rowBytes = width * 2;
		for ( var row = 0; row + rowBytes <= bytes.Length; row += rowBytes )
		{
			for ( var x = stride; x < width; x++ )
			{
				var p = row + ( x * 2 );
				var v = (ushort) ( ReadWord(bytes, p, little) +
								  ReadWord(bytes, p - ( stride * 2 ), little) );
				WriteWord(bytes, p, v, little);
			}
		}
	}

	private static ushort ReadWord(byte[] bytes, int p, bool little)
	{
		return little
			? (ushort) ( bytes[p] | ( bytes[p + 1] << 8 ) )
			: (ushort) ( ( bytes[p] << 8 ) | bytes[p + 1] );
	}

	private static void WriteWord(byte[] bytes, int p, ushort v, bool little)
	{
		bytes[little ? p : p + 1] = (byte) v;
		bytes[little ? p + 1 : p] = (byte) ( v >> 8 );
	}

	private static void ApplyLinearizationTable(TiffIfd raw, ushort[] mosaic)
	{
		var table = raw.UInts(TagLinearizationTable);
		if ( table is not { Length: > 0 } )
		{
			return;
		}

		var last = table.Length - 1;
		for ( var i = 0; i < mosaic.Length; i++ )
		{
			mosaic[i] = (ushort) table[Math.Min(mosaic[i], last)];
		}
	}

	private static ushort[] ReadPacked(byte[] data, int offset, int count, int bits, int width,
		int rows, int storedRows, bool little)
	{
		if ( bits is < 1 or > 16 )
		{
			throw new NotSupportedException($"{bits}-bit samples are not supported");
		}

		var rowBytes = ( ( width * bits ) + 7 ) / 8;
		if ( (long) rowBytes * storedRows > count )
		{
			throw new InvalidDataException("Block data too short");
		}

		var result = new ushort[width * rows];
		for ( var y = 0; y < storedRows; y++ )
		{
			var rowStart = offset + ( y * rowBytes );
			UnpackRow(data, rowStart, result, y * width, width, bits, little);
		}

		return result;
	}

	private static void UnpackRow(byte[] data, int rowStart, ushort[] result, int o, int width,
		int bits, bool little)
	{
		switch ( bits )
		{
			case 16:
				for ( var x = 0; x < width; x++ )
				{
					var p = rowStart + ( x * 2 );
					result[o + x] = little
						? (ushort) ( data[p] | ( data[p + 1] << 8 ) )
						: (ushort) ( ( data[p] << 8 ) | data[p + 1] );
				}

				break;
			case 8:
				for ( var x = 0; x < width; x++ )
				{
					result[o + x] = data[rowStart + x];
				}

				break;
			default:
				// MSB-first bit packing, rows start on a byte boundary
				var bitPos = 0L;
				for ( var x = 0; x < width; x++ )
				{
					var v = 0;
					for ( var b = 0; b < bits; b++, bitPos++ )
					{
						var bit = ( data[rowStart + (int) ( bitPos >> 3 )] >>
									( 7 - (int) ( bitPos & 7 ) ) ) & 1;
						v = ( v << 1 ) | bit;
					}

					result[o + x] = (ushort) v;
				}

				break;
		}
	}
}
