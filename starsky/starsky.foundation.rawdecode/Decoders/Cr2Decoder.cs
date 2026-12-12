using System;
using System.IO;
using starsky.foundation.rawdecode.Codecs;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Canon CR2: TIFF container whose raw IFD holds one lossless JPEG with 2 or 4 interleaved
///     components, optionally stored as vertical slices. sRAW and mRAW (YCbCr) take a path of their own.
/// </summary>
internal static class Cr2Decoder
{
	private const ushort TagSlices = 0xC640;
	private const ushort TagExifIfd = 34665;
	private const ushort TagMakerNote = 37500;
	private const ushort TagSensorInfo = 0x00E0;
	private const ushort TagColorData = 0x4001;

	public static bool IsCr2(byte[] data) =>
		data.Length > 16 && data[0] == 'I' && data[1] == 'I' && data[2] == 42 && data[3] == 0 &&
		data[8] == 'C' && data[9] == 'R' && data[10] == 2;

	public static RawImage Decode(byte[] data)
	{
		var tiff = new TiffReader(data);
		var ifds = tiff.ReadAllIfds();
		var raw = FindRawIfd(tiff, ifds) ??
				  throw new InvalidDataException("No lossless JPEG raw IFD in CR2");
		var offset = ( int ) raw.UInt(273, 0);
		var length = ( int ) raw.UInt(279, 0);
		// FindRawIfd has already checked the start of the strip
		if ( length <= 0 || ( long ) offset + length > data.Length )
		{
			throw new InvalidDataException("CR2 raw strip outside file");
		}

		var jpeg = LosslessJpegDecoder.Decode(data, offset, length);
		var make = ifds[0].Ascii(271) ?? "Canon";
		var model = ifds[0].Ascii(272) ?? string.Empty;
		if ( jpeg.Subsampling > 0 )
		{
			return Cr2SrawDecoder.Decode(jpeg, raw.UInts(TagSlices), tiff, ifds[0],
				ReadMakerNote(tiff, ifds[0]), make, model);
		}

		if ( jpeg.Components is not ( 2 or 4 ) )
		{
			throw new NotSupportedException("Unsupported number of components in the CR2 raw image");
		}

		var jwide = jpeg.FrameWidth * jpeg.Components;
		var jheight = jpeg.Height;
		var slices = raw.UInts(TagSlices);
		var mosaic = jpeg.Samples;
		if ( slices is { Length: 3 } && slices[0] > 0 )
		{
			(mosaic, jwide, jheight) = Unslice(jpeg.Samples, slices);
		}

		var maker = ReadMakerNote(tiff, ifds[0]);
		var sensor = maker?.UInts(TagSensorInfo);
		var left = 0;
		var top = 0;
		var width = jwide;
		var height = jheight;
		var black = new double[4];
		var cfa = new byte[] { 0, 1, 1, 2 };

		var area = ActiveArea(sensor, jwide, jheight);
		if ( area is var (l, t, r, b) )
		{
			// Masked (optical black) pixels left of / above the active area
			black = MeasureBlack(mosaic, jwide, l, t, r, b) ?? black;
			(left, top, width, height) = (l, t, r - l + 1, b - t + 1);
		}

		// Measuring the masked strip fails on some compacts; ColorData has the level where known
		black = ReadColorDataBlack(maker, tiff) ?? black;

		if ( left != 0 || top != 0 || width != jwide || height != jheight )
		{
			black = MosaicCrop.ReorderBlack(black, left, top);
			(mosaic, cfa) = MosaicCrop.Crop(mosaic, jwide, cfa, left, top, width, height);
		}

		var neutral = ReadNeutral(maker, tiff);
		// Bayer phase differs per camera model and the file does not say which it is
		cfa = CameraProfiles.FindCfa(make, model) ??
			  CfaDetector.Detect(mosaic, width, height, black, neutral) ?? cfa;
		var nominalWhite = ( 1 << jpeg.Precision ) - 1;

		return new RawImage
		{
			Make = make,
			Model = model,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = black,
			WhiteLevel = CfaDetector.DetectWhiteLevel(mosaic, nominalWhite, black),
			AsShotNeutral = neutral,
			Orientation = ReadOrientation(ifds[0])
		};
	}

	/// <summary>Left, top, right, bottom (inclusive) of the active area when the SensorInfo fits the image</summary>
	private static (int l, int t, int r, int b)? ActiveArea(uint[]? sensor, int jwide, int jheight)
	{
		if ( sensor is not { Length: > 8 } || sensor[1] != jwide || sensor[2] != jheight )
		{
			return null;
		}

		// unsigned, so the corner cannot be negative
		uint l = sensor[5], t = sensor[6], r = sensor[7], b = sensor[8];
		return r < jwide && b < jheight && r > l && b > t
			? (( int ) l, ( int ) t, ( int ) r, ( int ) b)
			: null;
	}

	internal static int ReadOrientation(TiffIfd ifd0)
	{
		var value = ( int ) ifd0.UInt(274, 1);
		return value is >= 1 and <= 8 ? value : 1;
	}

	private static TiffIfd? FindRawIfd(TiffReader tiff, System.Collections.Generic.List<TiffIfd> ifds)
	{
		foreach ( var ifd in ifds )
		{
			var offset = ( long ) ifd.UInt(273, 0);
			if ( offset <= 0 || !ifd.Has(279) || offset + 600 > tiff.Data.Length )
			{
				continue;
			}

			if ( tiff.Data[offset] != 0xFF || tiff.Data[offset + 1] != 0xD8 )
			{
				continue;
			}

			// The raw image is the JPEG with a lossless (SOF3) frame header
			for ( var i = offset + 2; i < offset + 598; i++ )
			{
				if ( tiff.Data[i] == 0xFF && tiff.Data[i + 1] == 0xC3 )
				{
					return ifd;
				}
			}
		}

		return null;
	}

	/// <summary>
	///     Canon stores wide sensors as vertical slices: the JPEG sample order is slice 0 top to
	///     bottom, then slice 1, and so on. Moves every sample to its sensor position.
	/// </summary>
	internal static (ushort[] mosaic, int width, int height) Unslice(ushort[] samples,
		uint[] slices)
	{
		// Unsigned values from the file: a cast to int would turn 0xFFFFFFFF into -1
		var fullSlices = ( long ) slices[0];
		var sliceWidth = ( long ) slices[1];
		var lastWidth = ( long ) slices[2];
		var jwide = ( fullSlices * sliceWidth ) + lastWidth;
		if ( fullSlices < 1 || fullSlices > 64 || sliceWidth <= 0 || lastWidth <= 0 ||
			 jwide > int.MaxValue ||
			 samples.Length % jwide != 0 )
		{
			throw new InvalidDataException("CR2 slice sizes do not match the sample count");
		}

		// The sensor is as wide as all slices together; its height follows from the sample count
		var height = ( int ) ( samples.Length / jwide );

		var result = new ushort[samples.Length];
		var fullSliceSamples = sliceWidth * height;
		for ( long i = 0; i < samples.Length; i++ )
		{
			var slice = i / fullSliceSamples;
			var last = slice >= fullSlices;
			if ( last )
			{
				slice = fullSlices;
			}

			var within = i - ( slice * fullSliceSamples );
			var w = last ? lastWidth : sliceWidth;
			var row = within / w;
			var col = ( within % w ) + ( slice * sliceWidth );
			result[( row * jwide ) + col] = samples[i];
		}

		return (result, ( int ) jwide, height);
	}

	private static double[]? MeasureBlack(ushort[] mosaic, int width, int left, int top,
		int right, int bottom)
	{
		// Left strip, skipping the outermost columns which can be unreliable
		if ( left >= 12 )
		{
			return MosaicCrop.MeanPerCell(mosaic, width, 4, top, left - 4, bottom + 1);
		}

		return top >= 12
			? MosaicCrop.MeanPerCell(mosaic, width, left, 4, right + 1, top - 4)
			: null;
	}

	private static TiffIfd? ReadMakerNote(TiffReader tiff, TiffIfd ifd0)
	{
		try
		{
			if ( !ifd0.Entries.TryGetValue(TagExifIfd, out var exifEntry) )
			{
				return null;
			}

			var exif = tiff.ReadIfdAt(tiff.ReadUInts(exifEntry)[0]);
			return exif.Entries.TryGetValue(TagMakerNote, out var note)
				? tiff.ReadIfdAt(note.DataOffset)
				: null;
		}
		catch ( Exception e ) when ( e is InvalidDataException or IndexOutOfRangeException )
		{
			return null;
		}
	}

	internal static uint[] ColorDataWords(TiffReader tiff, TiffEntry entry)
	{
		var values = tiff.ReadUInts(entry);
		if ( entry.Type != 7 )
		{
			return values;
		}

		// Stored as undefined bytes; the values are little endian 16 bit words
		var words = new uint[values.Length / 2];
		for ( var i = 0; i < words.Length; i++ )
		{
			words[i] = values[i * 2] | ( values[( i * 2 ) + 1] << 8 );
		}

		return words;
	}

	/// <summary>Per channel black level (RGGB) for the layouts where its position is known</summary>
	private static double[]? ReadColorDataBlack(TiffIfd? maker, TiffReader tiff)
	{
		if ( maker == null || !maker.Entries.TryGetValue(TagColorData, out var entry) ||
			 entry.Count != 5120 )
		{
			return null;
		}

		// the entry count was matched above, so the words cover every index used below
		var values = ColorDataWords(tiff, entry);
		const int index = 264;
		var black = new double[4];
		for ( var i = 0; i < 4; i++ )
		{
			if ( values[index + i] is 0 or > 2000 )
			{
				return null;
			}

			black[i] = values[index + i];
		}

		return black;
	}

	/// <summary>
	///     As-shot RGGB gains live in ColorData at an index that depends on the layout (by entry count).
	///     Unknown layouts return null and the renderer estimates white balance from the image.
	/// </summary>
	internal static double[]? ReadNeutral(TiffIfd? maker, TiffReader tiff)
	{
		if ( maker == null || !maker.Entries.TryGetValue(TagColorData, out var entry) )
		{
			return null;
		}

		var index = entry.Count switch
		{
			582 => 25,
			// -1D Mark II: as shot sits at 0x22
			653 => 34,
			// ColorData versions 3 to 8 (LibRaw: AsShot_Auto_MeasuredWB(0x3f)), by entry count
			674 or 692 or 702 or 796 or 1227 or 1250 or 1251 or 1273 or 1275 or 1312 or 1313 or 1316 or
				1337 or 1338 or 1346 or 1353 or 1506 or 1560 or 1592 or 1602 => 63,
			// PowerShot G10: the entry is stored as bytes, so this counts bytes
			5120 => 71,
			_ => -1
		};
		if ( index < 0 )
		{
			return null;
		}

		var values = ColorDataWords(tiff, entry);
		double r = values[index], g1 = values[index + 1], g2 = values[index + 2], b = values[index + 3];
		var g = ( g1 + g2 ) / 2;
		return r <= 0 || b <= 0 || g <= 0 ? null : [g / r, 1, g / b];
	}
}
