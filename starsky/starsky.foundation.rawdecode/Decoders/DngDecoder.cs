using System;
using System.Buffers.Binary;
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
///     Adobe DNG: a CFA raw IFD or a linear (already demosaiced, such as ProRAW) one. Compression:
///     none, lossless JPEG, deflate and lossy JPEG. Samples are integers or floating point.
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
	private const ushort TagBlackLevelDeltaH = 50715;
	private const ushort TagBlackLevelDeltaV = 50716;
	private const ushort TagAnalogBalance = 50727;
	private const ushort TagCameraCalibration1 = 50723;
	private const ushort TagCameraCalibration2 = 50724;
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
	private const ushort TagOpcodeList2 = 51009;
	private const uint CompressionLossyJpeg = 34892;
	private const uint CompressionDeflate = 8;
	// Pre-standard TIFF id of the same zlib stream; not in the DNG spec but written by some tools
	private const uint CompressionDeflateLegacy = 32946;

	private static bool IsDeflate(uint compression) =>
		compression is CompressionDeflate or CompressionDeflateLegacy;
	private const uint PhotometricCfa = 32803;
	private const uint PhotometricLinearRaw = 34892;
	private const ushort TagCalibrationIlluminant1 = 50778;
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
		var width = ( int ) raw.UInt(TagImageWidth, 0);
		var height = ( int ) raw.UInt(TagImageLength, 0);
		RawLimits.CheckImage(width, height, 1, tiff.Data.Length);

		var bits = ( int ) raw.UInt(TagBitsPerSample, 16);
		if ( raw.UInt(TagPhotometric, 0) == PhotometricCfa && raw.UInt(TagSamplesPerPixel, 1) != 1 )
		{
			throw new NotSupportedException("Only single sample per pixel CFA is supported");
		}

		var mosaic = Unpack(tiff, raw, width, height, bits);
		ApplyLinearizationTable(raw, mosaic);

		var linear = raw.UInt(TagPhotometric, 0) == PhotometricLinearRaw;
		var scale = FloatScale(raw);
		var white = ReadWhiteLevel(raw, bits, scale);
		var layout = linear
			? ReadLinearLayout(raw, mosaic, width, height)
			: ReadCfaLayout(raw, mosaic, width, height);
		(mosaic, width, height) = (layout.Mosaic, layout.Width, layout.Height);
		var cfa = layout.Cfa;
		var black = layout.Black;

		if ( scale > 1 )
		{
			black = black.Select(b => b * scale).ToArray();
		}

		var neutral = raw.Doubles(TagAsShotNeutral);
		var matrix = ReadColorMatrix(raw, ifds[0]);
		neutral ??= ifds[0].Doubles(TagAsShotNeutral);
		neutral ??= NeutralFromWhiteXy(ifds[0].Doubles(TagAsShotWhiteXy), matrix);

		return new RawImage
		{
			Make = ifds[0].Ascii(271) ?? string.Empty,
			Model = ifds[0].Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			IsDemosaiced = linear,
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

	private readonly record struct Layout(ushort[] Mosaic, int Width, int Height, byte[] Cfa,
		double[] Black);

	private static Layout ReadLinearLayout(TiffIfd raw, ushort[] mosaic, int width, int height)
	{
		var samples = ( int ) raw.UInt(TagSamplesPerPixel, 1);
		if ( samples is not ( 1 or 3 ) )
		{
			throw new NotSupportedException($"Linear DNG with {samples} planes is not supported");
		}

		var black = ReadLinearBlack(raw, samples);
		if ( samples == 1 )
		{
			mosaic = ExpandMono(mosaic);
		}

		var (cropped, w, h) = CropLinearActiveArea(raw, mosaic, width, height);
		return new Layout(cropped, w, h, [0, 1, 1, 2], black);
	}

	private static Layout ReadCfaLayout(TiffIfd raw, ushort[] mosaic, int width, int height)
	{
		var cfa = ReadCfaPattern(raw);
		var black = ReadBlackLevel(raw);
		var (cropped, w, h, pattern) = CropActiveArea(raw, mosaic, width, height, cfa);
		return new Layout(cropped, w, h, pattern, black);
	}

	private static double ReadWhiteLevel(TiffIfd raw, int bits, double scale)
	{
		if ( raw.UInt(TagCompression, 1) == CompressionLossyJpeg )
		{
			return 65535;
		}

		if ( raw.Doubles(TagWhiteLevel) is { Length: > 0 } whiteTag )
		{
			return whiteTag[0] * scale;
		}

		return scale > 1 ? 65535 : ( 1 << Math.Min(bits, 16) ) - 1.0;
	}

	/// <summary>
	///     The second matrix when it is for a daylight illuminant and the first one is not,
	///     else the first. The colour tags may sit on IFD0 while the raw data is in a SubIFD.
	/// </summary>
	private static double[]? ReadColorMatrix(TiffIfd raw, TiffIfd first)
	{
		var hasSecond = raw.Has(TagColorMatrix2) || first.Has(TagColorMatrix2);
		var useSecond = hasSecond &&
						IsDaylight(first.UInt(TagCalibrationIlluminant2, 0)) &&
						( !IsDaylight(first.UInt(TagCalibrationIlluminant1, 0)) ||
						  first.UInt(TagCalibrationIlluminant2, 0) == IlluminantD65 );
		var tag = useSecond ? TagColorMatrix2 : TagColorMatrix1;
		var matrix = raw.Doubles(tag) ?? first.Doubles(tag);
		if ( matrix is not { Length: 9 } )
		{
			return matrix;
		}

		// DNG spec: XYZtoCamera = AnalogBalance * CameraCalibration * ColorMatrix, the matrix that
		// belongs to AsShotNeutral
		var calibrationTag = useSecond ? TagCameraCalibration2 : TagCameraCalibration1;
		var calibration = raw.Doubles(calibrationTag) ?? first.Doubles(calibrationTag);
		var analog = raw.Doubles(TagAnalogBalance) ?? first.Doubles(TagAnalogBalance);
		return ApplyCalibration(matrix, calibration, analog);
	}

	private static double[] ApplyCalibration(double[] matrix, double[]? calibration, double[]? analog)
	{
		var result = ( double[] ) matrix.Clone();
		if ( calibration is { Length: 9 } && AllFinite(calibration) )
		{
			var product = new double[9];
			for ( var r = 0; r < 3; r++ )
			{
				for ( var c = 0; c < 3; c++ )
				{
					product[( r * 3 ) + c] = ( calibration[r * 3] * result[c] ) +
											 ( calibration[( r * 3 ) + 1] * result[3 + c] ) +
											 ( calibration[( r * 3 ) + 2] * result[6 + c] );
				}
			}

			result = product;
		}

		if ( analog is { Length: 3 } && AllFinite(analog) )
		{
			for ( var r = 0; r < 3; r++ )
			{
				for ( var c = 0; c < 3; c++ )
				{
					result[( r * 3 ) + c] *= analog[r];
				}
			}
		}

		return result;
	}

	/// <summary>Daylight, D55, D65, D75 and D50 (EXIF LightSource values)</summary>
	private static bool IsDaylight(uint illuminant) => illuminant is 1 or 20 or 21 or 22 or 23;

	private static byte[] ReadCfaPattern(TiffIfd raw)
	{
		var dim = raw.UInts(TagCfaRepeatPatternDim);
		var pattern = raw.UInts(TagCfaPattern);
		if ( dim is not { Length: 2 } || dim[0] != 2 || dim[1] != 2 || pattern is not { Length: 4 } )
		{
			throw new NotSupportedException("Only 2x2 Bayer CFA patterns are supported");
		}

		var cfa = new byte[4];
		for ( var i = 0; i < 4; i++ )
		{
			cfa[i] = ( byte ) pattern[i];
			if ( cfa[i] > 2 )
			{
				throw new NotSupportedException("Unsupported CFA colour");
			}
		}

		return cfa;
	}

	/// <summary>Floating point files that are normalised to 0..1 are stretched to the 16 bit range</summary>
	private static double FloatScale(TiffIfd raw)
	{
		if ( raw.UInt(TagSampleFormat, 1) != 3 )
		{
			return 1;
		}

		return raw.Doubles(TagWhiteLevel) is { Length: > 0 } w && w[0] > 1.5 ? 1 : 65535;
	}

	/// <summary>
	///     Black level per plane. The values repeat over the pattern in the order row, column,
	///     plane, so the planes are every <paramref name="samples" />th value.
	/// </summary>
	private static double[] ReadLinearBlack(TiffIfd raw, int samples)
	{
		var values = raw.Doubles(TagBlackLevel);
		var result = new double[3];
		if ( values is not { Length: > 0 } )
		{
			return result;
		}

		for ( var plane = 0; plane < 3; plane++ )
		{
			var p = samples == 1 ? 0 : plane;
			double sum = 0;
			var count = 0;
			for ( var i = p; i < values.Length; i += samples )
			{
				sum += values[i];
				count++;
			}

			result[plane] = count == 0 ? 0 : sum / count;
		}

		return result;
	}

	private static ushort[] ExpandMono(ushort[] mono)
	{
		var rgb = new ushort[mono.Length * 3];
		for ( var i = 0; i < mono.Length; i++ )
		{
			rgb[i * 3] = rgb[( i * 3 ) + 1] = rgb[( i * 3 ) + 2] = mono[i];
		}

		return rgb;
	}

	/// <summary>Top, left, bottom, right of an active area that really is smaller than the image</summary>
	private static (int Top, int Left, int Bottom, int Right)? ActiveRectangle(TiffIfd raw,
		int width, int height)
	{
		var area = raw.UInts(TagActiveArea);
		if ( area is not { Length: 4 } )
		{
			return null;
		}

		int top = ( int ) area[0], left = ( int ) area[1], bottom = ( int ) area[2],
			right = ( int ) area[3];
		var outside = top < 0 || left < 0 || bottom > height || right > width;
		var empty = bottom <= top || right <= left;
		var whole = top == 0 && left == 0 && bottom == height && right == width;
		return outside || empty || whole ? null : (top, left, bottom, right);
	}

	private static (ushort[] mosaic, int width, int height) CropLinearActiveArea(TiffIfd raw,
		ushort[] mosaic, int width, int height)
	{
		if ( ActiveRectangle(raw, width, height) is not var (top, left, bottom, right) )
		{
			return (mosaic, width, height);
		}

		var newWidth = right - left;
		var cropped = new ushort[newWidth * ( bottom - top ) * 3];
		for ( var y = top; y < bottom; y++ )
		{
			Array.Copy(mosaic, ( ( y * width ) + left ) * 3, cropped, ( y - top ) * newWidth * 3,
				newWidth * 3);
		}

		return (cropped, newWidth, bottom - top);
	}

	private static int ReadOrientation(TiffIfd ifd0)
	{
		var value = ( int ) ifd0.UInt(TagOrientation, 1);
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

		int x = ( int ) Math.Round(origin[0]), y = ( int ) Math.Round(origin[1]);
		int w = ( int ) Math.Round(size[0]), h = ( int ) Math.Round(size[1]);
		return MosaicCrop.IsSmallerWindow(x, y, w, h, width, height) ? [x, y, w, h] : null;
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
			var photometric = ifd.UInt(TagPhotometric, 0);
			if ( photometric != PhotometricCfa && photometric != PhotometricLinearRaw )
			{
				continue;
			}

			var area = ( long ) ifd.UInt(TagImageWidth, 0) * ifd.UInt(TagImageLength, 0);
			if ( area > bestArea )
			{
				best = ifd;
				bestArea = area;
			}
		}

		return best ?? throw new NotSupportedException(
			"No CFA or linear raw image in DNG");
	}

	/// <summary>BlackLevel plus the mean of the per column and per row deltas (LibRaw does the same)</summary>
	private static double[] ReadBlackLevel(TiffIfd raw)
	{
		var result = ReadBaseBlackLevel(raw);
		var delta = Mean(raw.Doubles(TagBlackLevelDeltaH)) + Mean(raw.Doubles(TagBlackLevelDeltaV));
		if ( delta != 0 )
		{
			for ( var i = 0; i < result.Length; i++ )
			{
				result[i] += delta;
			}
		}

		return result;
	}

	private static double Mean(double[]? values) =>
		values is { Length: > 0 } && AllFinite(values) ? values.Average() : 0;

	// A loop instead of All(double.IsFinite): the cached method-group delegate is shared by
	// every call site, which leaves a branch per site that depends on test order
	private static bool AllFinite(double[] values)
	{
		foreach ( var value in values )
		{
			if ( !double.IsFinite(value) )
			{
				return false;
			}
		}

		return true;
	}

	private static double[] ReadBaseBlackLevel(TiffIfd raw)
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
		if ( ActiveRectangle(raw, width, height) is not var (top, left, bottom, right) )
		{
			return (mosaic, width, height, cfa);
		}

		var newWidth = right - left;
		var newHeight = bottom - top;
		var (cropped, shifted) =
			MosaicCrop.Crop(mosaic, width, cfa, left, top, newWidth, newHeight);
		return (cropped, newWidth, newHeight, shifted);
	}

	/// <param name="compressionOverride">For vendors that label plain 16 bit words with their own compression id</param>
	internal static ushort[] Unpack(TiffReader tiff, TiffIfd raw, int width, int height, int bits,
		uint? compressionOverride = null)
	{
		var samples = ( int ) raw.UInt(TagSamplesPerPixel, 1);
		if ( samples is < 1 or > 4 )
		{
			throw new NotSupportedException($"{samples} samples per pixel are not supported");
		}

		var format = raw.UInt(TagSampleFormat, 1);
		if ( format is not ( 1 or 3 ) )
		{
			throw new NotSupportedException("Signed samples are not supported");
		}

		var tiled = raw.Has(TagTileWidth) && raw.Has(TagTileOffsets);
		var (offsets, counts) = ReadBlockLocations(raw, tiled);

		var (blockWidth, blockHeight) = ReadBlockSize(raw, tiled, width, height);
		var across = ( width + blockWidth - 1 ) / blockWidth;
		var down = ( height + blockHeight - 1 ) / blockHeight;
		if ( ( long ) across * down != offsets.Length )
		{
			throw new InvalidDataException("Tile or strip count does not match image size");
		}

		var compression = compressionOverride ?? raw.UInt(TagCompression, 1);
		var curves = compression == CompressionLossyJpeg ? ReadLossyCurves(raw) : null;
		var codec = new BlockCodec(compression, raw.UInt(TagPredictor, 1), bits, format == 3,
			samples, FloatScale(raw), curves);
		RawLimits.CheckImage(width, height, samples, tiff.Data.Length);
		var mosaic = new ushort[width * height * samples];
		for ( var i = 0; i < offsets.Length; i++ )
		{
			if ( ( long ) offsets[i] + counts[i] > tiff.Data.Length )
			{
				throw new InvalidDataException("Block outside file");
			}

			var x0 = i % across * blockWidth;
			var y0 = i / across * blockHeight;
			// The last strip is shorter; tiles are always stored in full
			var storedRows = tiled ? blockHeight : Math.Min(blockHeight, height - y0);
			var block = DecodeBlock(tiff, codec, ( int ) offsets[i], ( int ) counts[i],
				new BlockSize(blockWidth * samples, blockHeight, storedRows));
			var copyWidth = Math.Min(blockWidth, width - x0) * samples;
			var copyHeight = Math.Min(blockHeight, height - y0);
			for ( var y = 0; y < copyHeight; y++ )
			{
				Array.Copy(block, y * blockWidth * samples, mosaic,
					( ( ( y0 + y ) * width ) + x0 ) * samples, copyWidth);
			}
		}

		return mosaic;
	}

	private static (uint[] Offsets, uint[] Counts) ReadBlockLocations(TiffIfd raw, bool tiled)
	{
		var offsets = raw.UInts(tiled ? TagTileOffsets : TagStripOffsets) ??
					  throw new InvalidDataException("No strip or tile offsets");
		var counts = raw.UInts(tiled ? TagTileByteCounts : TagStripByteCounts) ??
					 throw new InvalidDataException("No strip or tile byte counts");
		if ( offsets.Length != counts.Length || offsets.Length == 0 )
		{
			throw new InvalidDataException("Strip offsets and byte counts do not match");
		}

		return (offsets, counts);
	}

	private static (int Width, int Height) ReadBlockSize(TiffIfd raw, bool tiled, int width,
		int height)
	{
		var blockWidth = tiled ? ( int ) raw.UInt(TagTileWidth, 0) : width;
		var blockHeight = tiled
			? ( int ) raw.UInt(TagTileLength, 0)
			: ( int ) Math.Min(raw.UInt(TagRowsPerStrip, ( uint ) height), ( uint ) height);
		if ( blockWidth <= 0 || blockHeight <= 0 )
		{
			throw new InvalidDataException("Bad tile or strip size");
		}

		return (blockWidth, blockHeight);
	}

	private readonly record struct BlockSize(int Width, int Height, int StoredRows);

	private readonly record struct BlockCodec(uint Compression, uint Predictor, int Bits,
		bool Float, int Samples, double Scale, ushort[][]? Curves = null);

	private static ushort[] DecodeBlock(TiffReader tiff, BlockCodec codec, int offset, int count,
		BlockSize size)
	{
		if ( codec.Float )
		{
			return DecodeFloatBlock(tiff, codec, offset, count, size);
		}

		if ( !IntegerPredictorStrides.TryGetValue(codec.Predictor, out var predictorStride) )
		{
			throw new NotSupportedException($"DNG predictor {codec.Predictor} is not supported");
		}

		if ( predictorStride > 0 && codec.Bits != 16 )
		{
			throw new NotSupportedException("Horizontal predictor is only supported for 16-bit");
		}

		if ( codec.Compression == 1 )
		{
			return ReadPacked(tiff.Data, offset, count, codec.Bits, size, tiff.Little);
		}

		if ( codec.Compression == 7 )
		{
			return DecodeLosslessJpegBlock(tiff, offset, count, size);
		}

		if ( codec.Compression == CompressionLossyJpeg )
		{
			return DecodeLossyJpegBlock(tiff, codec, offset, count, size);
		}

		if ( !IsDeflate(codec.Compression) )
		{
			throw new NotSupportedException($"DNG compression {codec.Compression} is not supported");
		}

		var bytes = Inflate(tiff.Data, offset, count, size);
		if ( predictorStride > 0 )
		{
			// the samples of one pixel are neighbours in the row
			ApplyHorizontalPredictor16(bytes, size.Width, predictorStride * codec.Samples,
				tiff.Little);
		}

		return ReadPacked(bytes, 0, bytes.Length, codec.Bits, size, tiff.Little);
	}

	/// <summary>Predictor tag value to the number of samples the differences reach back</summary>
	private static readonly Dictionary<uint, int> IntegerPredictorStrides = new()
	{
		[1] = 0,
		[2] = 1,
		[34892] = 2,
		[34893] = 4
	};

	private static readonly Dictionary<uint, int> FloatPredictorStrides = new()
	{
		[3] = 1,
		[34894] = 2,
		[34895] = 4
	};

	/// <summary>
	///     Half, 24 bit and single precision samples. Deflated blocks use the floating point
	///     predictor: every row is stored as byte planes (most significant first), and the bytes
	///     of the row are delta coded.
	/// </summary>
	private static ushort[] DecodeFloatBlock(TiffReader tiff, BlockCodec codec, int offset,
		int count, BlockSize size)
	{
		var bytesPerSample = codec.Bits / 8;
		if ( codec.Bits is not ( 16 or 24 or 32 ) )
		{
			throw new NotSupportedException($"{codec.Bits}-bit floating point is not supported");
		}

		var deflated = IsDeflate(codec.Compression);
		var (data, start) = FloatSource(tiff, codec, offset, count, size, deflated);

		if ( !FloatPredictorStrides.TryGetValue(codec.Predictor, out var predictorStride) )
		{
			// plain floats need no predictor, deflated ones cannot do without
			if ( codec.Predictor != 1 || deflated )
			{
				throw new NotSupportedException(
					$"DNG predictor {codec.Predictor} is not supported for floating point");
			}

			predictorStride = 0;
		}

		var rowBytes = size.Width * bytesPerSample;
		var available = deflated ? data.Length : count;
		if ( ( long ) rowBytes * size.StoredRows > available )
		{
			throw new InvalidDataException("Block data too short");
		}

		var result = new ushort[size.Width * size.Height];
		for ( var y = 0; y < size.StoredRows; y++ )
		{
			RawDeadline.Check();
			var row = start + ( y * rowBytes );
			if ( predictorStride > 0 )
			{
				UndoFloatPredictor(data, row, rowBytes, predictorStride * codec.Samples);
			}

			for ( var x = 0; x < size.Width; x++ )
			{
				var value = ReadFloat(data, row, x, size.Width, bytesPerSample, predictorStride > 0,
					tiff.Little);
				result[( y * size.Width ) + x] = ToSample(value, codec.Scale);
			}
		}

		return result;
	}

	/// <summary>The bytes of a floating point block and where they start; only plain or deflated</summary>
	private static (byte[] Data, int Start) FloatSource(TiffReader tiff, BlockCodec codec,
		int offset, int count, BlockSize size, bool deflated)
	{
		if ( deflated )
		{
			return (Inflate(tiff.Data, offset, count, size), 0);
		}

		return codec.Compression == 1
			? (tiff.Data, offset)
			: throw new NotSupportedException(
				$"DNG compression {codec.Compression} is not supported for floating point");
	}

	private static ushort ToSample(float value, double scale) =>
		float.IsFinite(value) ? ( ushort ) Math.Clamp(Math.Round(value * scale), 0, 65535) : ( ushort ) 0;

	private static void UndoFloatPredictor(byte[] data, int row, int rowBytes, int stride)
	{
		for ( var i = stride; i < rowBytes; i++ )
		{
			data[row + i] += data[row + i - stride];
		}
	}

	private static float ReadFloat(byte[] data, int row, int x, int width, int bytesPerSample,
		bool planar, bool little)
	{
		uint bits = 0;
		for ( var k = 0; k < bytesPerSample; k++ )
		{
			// planar rows hold the most significant bytes first, plain ones follow the file order
			int index;
			if ( planar )
			{
				index = row + ( k * width ) + x;
			}
			else
			{
				var byteInSample = little ? bytesPerSample - 1 - k : k;
				index = row + ( x * bytesPerSample ) + byteInSample;
			}

			bits = ( bits << 8 ) | data[index];
		}

		return bytesPerSample switch
		{
			2 => ( float ) BitConverter.UInt16BitsToHalf(( ushort ) bits),
			3 => Fp24ToFloat(bits),
			_ => BitConverter.UInt32BitsToSingle(bits)
		};
	}

	/// <summary>Adobe's 24 bit float: 1 sign bit, 7 exponent bits (bias 63), 16 mantissa bits</summary>
	private static float Fp24ToFloat(uint bits)
	{
		var sign = ( bits >> 23 ) & 1;
		var exponent = ( int ) ( ( bits >> 16 ) & 0x7f );
		var mantissa = ( int ) ( bits & 0xffff );
		if ( exponent == 0 && mantissa == 0 )
		{
			return sign == 1 ? -0f : 0f;
		}

		if ( exponent == 127 )
		{
			// the largest values stand for infinity; a mantissa makes it not a number
			if ( mantissa != 0 )
			{
				return 0;
			}

			return sign == 1 ? float.MinValue : float.MaxValue;
		}

		var value = exponent == 0
			? mantissa / 65536.0 * Math.Pow(2, -62)
			: ( 1 + ( mantissa / 65536.0 ) ) * Math.Pow(2, exponent - 63);
		return ( float ) ( sign == 1 ? -value : value );
	}

	/// <summary>Baseline JPEG tiles hold gamma encoded 8 bit values; the curves make them linear</summary>
	private static ushort[] DecodeLossyJpegBlock(TiffReader tiff, BlockCodec codec, int offset,
		int count, BlockSize size)
	{
		// the caller has checked that the block lies inside the file
		var jpeg = BaselineJpegDecoder.Decode(tiff.Data, offset, count);
		var samples = codec.Samples;
		if ( jpeg.Components != samples || codec.Curves == null )
		{
			throw new InvalidDataException("JPEG tile does not match the DNG description");
		}

		var width = size.Width / samples;
		var block = new ushort[size.Width * size.Height];
		for ( var y = 0; y < Math.Min(jpeg.Height, size.Height); y++ )
		{
			RawDeadline.Check();
			for ( var x = 0; x < Math.Min(jpeg.Width, width); x++ )
			{
				for ( var c = 0; c < samples; c++ )
				{
					block[( ( ( y * width ) + x ) * samples ) + c] =
						codec.Curves[c][jpeg.Pixels[( ( ( y * jpeg.Width ) + x ) * samples ) + c]];
				}
			}
		}

		return block;
	}

	/// <summary>
	///     Linearisation of lossy DNG: the polynomials of the MapPolynomial opcodes in
	///     OpcodeList2, which are applied to the 8 bit value as a fraction of 255. Without
	///     one the values are sRGB encoded.
	/// </summary>
	private static ushort[][] ReadLossyCurves(TiffIfd raw)
	{
		var curves = new ushort[4][];
		for ( var c = 0; c < 4; c++ )
		{
			curves[c] = new ushort[256];
			for ( var i = 0; i < 256; i++ )
			{
				var v = i / 255.0;
				var linear = v <= 0.04045 ? v / 12.92 : Math.Pow(( v + 0.055 ) / 1.055, 2.4);
				curves[c][i] = ( ushort ) Math.Round(linear * 65535);
			}
		}

		var list = raw.UInts(TagOpcodeList2);
		if ( list == null )
		{
			return curves;
		}

		var bytes = new byte[list.Length];
		for ( var i = 0; i < bytes.Length; i++ )
		{
			bytes[i] = ( byte ) list[i];
		}

		ApplyPolynomialOpcodes(bytes, curves);
		return curves;
	}

	/// <summary>Opcode lists are big endian: count, then id, version, flags, size and parameters</summary>
	private static void ApplyPolynomialOpcodes(byte[] bytes, ushort[][] curves)
	{
		const int mapPolynomial = 8;
		var p = 4;
		var count = bytes.Length < 4 ? 0 : ( int ) Math.Min(BinaryPrimitives.ReadUInt32BigEndian(bytes), 1024);
		for ( var n = 0; n < count && p + 16 <= bytes.Length; n++ )
		{
			var id = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(p));
			var size = ( int ) BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(p + 12));
			var body = p + 16;
			p = body + size;
			if ( size < 0 || p > bytes.Length )
			{
				return;
			}

			if ( id != mapPolynomial || size < 40 )
			{
				continue;
			}

			if ( ReadPolynomial(bytes, body, size) is not var (plane, planes, coefficients) )
			{
				continue;
			}

			for ( var c = plane; c < Math.Min(4, plane + planes); c++ )
			{
				ApplyPolynomial(curves[c], coefficients);
			}
		}
	}

	private static (int Plane, int Planes, double[] Coefficients)? ReadPolynomial(byte[] bytes,
		int body, int size)
	{
		var plane = ( int ) BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(body + 16));
		var planes = ( int ) BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(body + 20));
		var degree = ( int ) BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(body + 32));
		if ( plane is < 0 or > 3 || planes < 1 || degree is < 0 or > 8 ||
			 size < 36 + ( ( degree + 1 ) * 8 ) )
		{
			return null;
		}

		var coefficients = new double[degree + 1];
		for ( var i = 0; i <= degree; i++ )
		{
			coefficients[i] = BitConverter.Int64BitsToDouble(
				BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(body + 36 + ( i * 8 ))));
		}

		return (plane, planes, coefficients);
	}

	private static void ApplyPolynomial(ushort[] curve, double[] coefficients)
	{
		for ( var i = 0; i < 256; i++ )
		{
			double total = 0;
			for ( var j = coefficients.Length - 1; j >= 0; j-- )
			{
				total = ( total * ( i / 255.0 ) ) + coefficients[j];
			}

			curve[i] = ( ushort ) Math.Clamp(Math.Round(total * 65535), 0, 65535);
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
			RawDeadline.Check();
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
		var limit = ( ( long ) size.Width * size.Height * 4 ) + 1024;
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
			RawDeadline.Check();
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
				var v = ( ushort ) ( ReadWord(bytes, p, little) +
								  ReadWord(bytes, p - ( stride * 2 ), little) );
				WriteWord(bytes, p, v, little);
			}
		}
	}

	private static ushort ReadWord(byte[] bytes, int p, bool little)
	{
		return little
			? ( ushort ) ( bytes[p] | ( bytes[p + 1] << 8 ) )
			: ( ushort ) ( ( bytes[p] << 8 ) | bytes[p + 1] );
	}

	private static void WriteWord(byte[] bytes, int p, ushort v, bool little)
	{
		bytes[little ? p : p + 1] = ( byte ) v;
		bytes[little ? p + 1 : p] = ( byte ) ( v >> 8 );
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
			mosaic[i] = ( ushort ) table[Math.Min(mosaic[i], last)];
		}
	}

	private static ushort[] ReadPacked(byte[] data, int offset, int count, int bits, BlockSize size,
		bool little)
	{
		var (width, rows, storedRows) = size;
		if ( bits is < 1 or > 16 )
		{
			throw new NotSupportedException($"{bits}-bit samples are not supported");
		}

		var rowBytes = ( ( width * bits ) + 7 ) / 8;
		if ( ( long ) rowBytes * storedRows > count )
		{
			throw new InvalidDataException("Block data too short");
		}

		var result = new ushort[width * rows];
		for ( var y = 0; y < storedRows; y++ )
		{
			RawDeadline.Check();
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
						? ( ushort ) ( data[p] | ( data[p + 1] << 8 ) )
						: ( ushort ) ( ( data[p] << 8 ) | data[p + 1] );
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
						var bit = ( data[rowStart + ( int ) ( bitPos >> 3 )] >>
									( 7 - ( int ) ( bitPos & 7 ) ) ) & 1;
						v = ( v << 1 ) | bit;
					}

					result[o + x] = ( ushort ) v;
				}

				break;
		}
	}
}
