using System;
using System.Collections.Generic;
using System.Linq;
using starsky.foundation.rawdecode.Codecs;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Canon sRAW and mRAW: not a mosaic but a YCbCr image with the chroma at half resolution
///     (twice as many luma samples), stored in the lossless JPEG of a CR2.
/// </summary>
internal static class Cr2SrawDecoder
{
	private const ushort TagModelId = 0x0010;
	private const ushort TagFirmware = 0x0007;
	private const ushort TagColorData = 0x4001;
	private const int ChromaCentre = 16384;

	/// <summary>The models whose chroma is scaled up and mixed with weights of their own</summary>
	private static readonly uint[] ScaledChromaModels =
		[0x80000218, 0x80000250, 0x80000261, 0x80000281, 0x80000287];

	private const uint Eos5DMarkII = 0x80000218;
	private const uint Eos1DMarkIV = 0x80000281;

	public static RawImage Decode(LosslessJpegDecoder.Result jpeg, uint[]? slices, TiffReader tiff,
		TiffIfd ifd0, TiffIfd? maker, string make, string model)
	{
		var clrs = jpeg.Components;
		var rowHeight = ( clrs >> 1 ) - 1;
		var samples = jpeg.Samples;
		var rowSamples = jpeg.FrameWidth * clrs;
		var rows = jpeg.Height;
		if ( slices is { Length: 3 } && slices[0] > 0 )
		{
			(samples, rowSamples, rows) = Cr2Decoder.Unslice(samples, slices);
		}

		var width = rowSamples / clrs * 2;
		var height = rows * rowHeight;
		var planes = Unpack(samples, clrs, width, height, rowSamples);
		InterpolateChroma(planes, width, height, jpeg.Subsampling);

		var modelId = maker?.UInt(TagModelId, 0) ?? 0;
		var rgb = ToRgb(planes, width, height, jpeg.Subsampling, modelId,
			ReadFirmware(maker), ReadMultipliers(maker, tiff));
		(rgb, width, height) = CropToSensor(rgb, width, height, maker);

		return new RawImage
		{
			Make = make,
			Model = model,
			Width = width,
			Height = height,
			Mosaic = rgb,
			IsDemosaiced = true,
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = new double[3],
			WhiteLevel = 16383,
			// the multipliers above only rescale the planes; the white balance is the usual one
			AsShotNeutral = Cr2Decoder.ReadNeutral(maker, tiff),
			Orientation = Cr2Decoder.ReadOrientation(ifd0)
		};
	}

	/// <summary>The pixel count the camera reports can be smaller than what the scan holds</summary>
	private static (ushort[] rgb, int width, int height) CropToSensor(ushort[] rgb, int width,
		int height, TiffIfd? maker)
	{
		var sensor = maker?.UInts(0x00E0);
		if ( sensor is not { Length: > 2 } || sensor[1] > width || sensor[2] > height ||
			 sensor[1] == 0 || sensor[2] == 0 ||
			 ( sensor[1] == width && sensor[2] == height ) )
		{
			return (rgb, width, height);
		}

		var w = ( int ) sensor[1];
		var h = ( int ) sensor[2];
		var result = new ushort[w * h * 3];
		for ( var y = 0; y < h; y++ )
		{
			Array.Copy(rgb, y * width * 3, result, y * w * 3, w * 3);
		}

		return (result, w, h);
	}

	/// <summary>Luma at every pixel, chroma only where a unit starts (even rows and columns)</summary>
	private static int[][] Unpack(ushort[] samples, int clrs, int width, int height, int rowSamples)
	{
		var y = new int[width * height];
		var cb = new int[width * height];
		var cr = new int[width * height];
		var unitsPerRow = rowSamples / clrs;
		var rowCount = samples.Length / rowSamples;
		var rowHeight = ( clrs >> 1 ) - 1;
		for ( var r = 0; r < rowCount; r++ )
		{
			RawDeadline.Check();
			for ( var u = 0; u < unitsPerRow; u++ )
			{
				var s = ( ( r * unitsPerRow ) + u ) * clrs;
				var row = r * rowHeight;
				var col = u * 2;
				for ( var c = 0; c < clrs - 2; c++ )
				{
					y[( ( row + ( c >> 1 ) ) * width ) + col + ( c & 1 )] = samples[s + c];
				}

				cb[( row * width ) + col] = samples[s + clrs - 2] - ChromaCentre;
				cr[( row * width ) + col] = samples[s + clrs - 1] - ChromaCentre;
			}
		}

		return [y, cb, cr];
	}

	/// <summary>Fills the rows and columns that carry no chroma from their neighbours</summary>
	private static void InterpolateChroma(int[][] planes, int width, int height, int sraw)
	{
		for ( var c = 1; c < 3; c++ )
		{
			var p = planes[c];
			for ( var row = 0; row < height; row++ )
			{
				RawDeadline.Check();
				if ( ( row & ( sraw >> 1 ) ) != 0 )
				{
					InterpolateRowFromAboveAndBelow(p, row, width, height);
				}

				InterpolateOddColumns(p, row, width);
			}
		}
	}

	private static void InterpolateRowFromAboveAndBelow(int[] plane, int row, int width, int height)
	{
		for ( var col = 0; col < width; col += 2 )
		{
			var i = ( row * width ) + col;
			plane[i] = row == height - 1
				? plane[i - width]
				: ( plane[i - width] + plane[i + width] + 1 ) >> 1;
		}
	}

	private static void InterpolateOddColumns(int[] plane, int row, int width)
	{
		for ( var col = 1; col < width; col += 2 )
		{
			var i = ( row * width ) + col;
			plane[i] = col == width - 1
				? plane[i - 1]
				: ( plane[i - 1] + plane[i + 1] + 1 ) >> 1;
		}
	}

	private static ushort[] ToRgb(int[][] planes, int width, int height, int sraw, uint modelId,
		int firmware, int[] multiplier)
	{
		var scaled = Array.IndexOf(ScaledChromaModels, modelId) >= 0;
		var hue = modelId >= Eos1DMarkIV || ( modelId == Eos5DMarkII && firmware > 1000006 )
			? sraw << 1
			: ( sraw + 1 ) << 2;
		var result = new ushort[width * height * 3];
		for ( var i = 0; i < width * height; i++ )
		{
			int luma = planes[0][i], cb = planes[1][i], cr = planes[2][i];
			int r, g, b;
			if ( scaled )
			{
				cb = ( cb << 2 ) + hue;
				cr = ( cr << 2 ) + hue;
				r = luma + ( ( ( 50 * cb ) + ( 22929 * cr ) ) >> 14 );
				g = luma + ( ( ( -5640 * cb ) - ( 11751 * cr ) ) >> 14 );
				b = luma + ( ( ( 29040 * cb ) - ( 101 * cr ) ) >> 14 );
			}
			else
			{
				if ( modelId < Eos5DMarkII )
				{
					luma -= 512;
				}

				r = luma + cr;
				b = luma + cb;
				g = luma + ( ( ( -778 * cb ) - ( cr << 11 ) ) >> 12 );
			}

			result[i * 3] = Clip(r * multiplier[0] >> 10);
			result[( i * 3 ) + 1] = Clip(g * multiplier[1] >> 10);
			result[( i * 3 ) + 2] = Clip(b * multiplier[2] >> 10);
		}

		return result;
	}

	private static ushort Clip(int value) => ( ushort ) Math.Clamp(value, 0, 32767);

	/// <summary>"2.0.3" in the firmware string, as a number: 2000003</summary>
	private static int ReadFirmware(TiffIfd? maker)
	{
		var text = maker?.Ascii(TagFirmware);
		if ( text == null )
		{
			return 0;
		}

		var start = 0;
		while ( start < text.Length && !char.IsDigit(text[start]) )
		{
			start++;
		}

		var parts = text[start..].Split('.', 4, StringSplitOptions.RemoveEmptyEntries);
		var number = 0;
		for ( var i = 0; i < 3; i++ )
		{
			var digits = i < parts.Length ? new string(parts[i].TakeWhile(char.IsDigit).ToArray()) : string.Empty;
			number = ( number * 1000 ) + ( int.TryParse(digits, out var d) ? d : 0 );
		}

		return number;
	}

	/// <summary>Where in ColorData the white balance for the sRAW conversion sits, by layout</summary>
	private static int MultiplierIndex(uint count) =>
		MultiplierIndexByCount.GetValueOrDefault(count, -1);

	private static readonly Dictionary<uint, int> MultiplierIndexByCount = new()
	{
		[674] = 0x4e,
		[692] = 0x4e,
		[702] = 0x4e,
		[1227] = 0x4e,
		[1250] = 0x4e,
		[1251] = 0x4e,
		[1337] = 0x4e,
		[1338] = 0x4e,
		[1346] = 0x4e,
		[1273] = 0x62,
		[1275] = 0x62,
		[1312] = 0x7b,
		[1313] = 0x7b,
		[1316] = 0x7b,
		[1506] = 0x7b,
		[1560] = 0x80,
		[1592] = 0x80,
		[1353] = 0x80,
		[1602] = 0x80
	};

	/// <summary>
	///     Gains for red, green and blue in 1/1024 units. The largest of the four recorded
	///     values sets the overall scale, so the multipliers are not relative to green.
	/// </summary>
	private static int[] ReadMultipliers(TiffIfd? maker, TiffReader tiff)
	{
		int[] identity = [1024, 1024, 1024];
		if ( maker == null || !maker.Entries.TryGetValue(TagColorData, out var entry) )
		{
			return identity;
		}

		var index = MultiplierIndex(entry.Count);
		if ( index < 0 )
		{
			return identity;
		}

		var words = Cr2Decoder.ColorDataWords(tiff, entry);
		// recorded as red, green, green, blue
		var values = new List<uint> { words[index], words[index + 1], words[index + 2], words[index + 3] };
		var scale = ( float ) values.Max() / 1024f;
		return
		[
			(ushort) ( words[index] * scale ), (ushort) ( words[index + 1] * scale ),
			(ushort) ( words[index + 3] * scale )
		];
	}
}
