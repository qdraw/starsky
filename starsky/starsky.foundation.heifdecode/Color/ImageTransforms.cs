using System.IO;
using System;
using System.Collections.Generic;
using starsky.foundation.heifdecode.Container;

namespace starsky.foundation.heifdecode.Color;

/// <summary>clap, irot and imir applied to interleaved pixels, in the order the file lists them</summary>
internal static class ImageTransforms
{
	public static (byte[] Pixels, int Width, int Height) Apply(byte[] pixels, int width, int height,
		int channels, IEnumerable<HeifProperty> transforms)
	{
		foreach ( var transform in transforms )
		{
			switch ( transform )
			{
				case CleanAperture clap:
					(pixels, width, height) = Crop(pixels, width, height, channels, clap);
					break;
				case ImageRotation rotation:
					(pixels, width, height) = Rotate(pixels, width, height, channels, rotation.QuarterTurns & 3);
					break;
				case ImageMirror mirror:
					pixels = Mirror(pixels, width, height, channels, mirror.Axis);
					break;
			}
		}

		return (pixels, width, height);
	}

	private static (byte[], int, int) Crop(byte[] pixels, int width, int height, int channels, CleanAperture clap)
	{
		if ( clap.WidthDenominator == 0 || clap.HeightDenominator == 0 || clap.HorizontalOffsetDenominator == 0 ||
		     clap.VerticalOffsetDenominator == 0 )
		{
			throw new InvalidDataException("clap with a zero denominator");
		}

		var cropWidth = ( double ) clap.WidthNumerator / clap.WidthDenominator;
		var cropHeight = ( double ) clap.HeightNumerator / clap.HeightDenominator;
		var centreX = ( width / 2.0 ) + ( ( double ) clap.HorizontalOffsetNumerator / clap.HorizontalOffsetDenominator );
		var centreY = ( height / 2.0 ) + ( ( double ) clap.VerticalOffsetNumerator / clap.VerticalOffsetDenominator );
		var left = ( int ) Math.Round(centreX - ( cropWidth / 2 ));
		var top = ( int ) Math.Round(centreY - ( cropHeight / 2 ));
		var w = ( int ) Math.Round(cropWidth);
		var h = ( int ) Math.Round(cropHeight);
		if ( w <= 0 || h <= 0 || left < 0 || top < 0 || left + w > width || top + h > height )
		{
			throw new InvalidDataException("clap lies outside the image");
		}

		var result = new byte[w * h * channels];
		for ( var y = 0; y < h; y++ )
		{
			Buffer.BlockCopy(pixels, ( ( ( top + y ) * width ) + left ) * channels, result, y * w * channels,
				w * channels);
		}

		return (result, w, h);
	}

	/// <summary>Counter clockwise quarter turns</summary>
	private static (byte[], int, int) Rotate(byte[] pixels, int width, int height, int channels, int turns)
	{
		if ( turns == 0 )
		{
			return (pixels, width, height);
		}

		var (nw, nh) = turns == 2 ? (width, height) : (height, width);
		var result = new byte[pixels.Length];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var (nx, ny) = turns switch
				{
					1 => (y, width - 1 - x),
					2 => (width - 1 - x, height - 1 - y),
					_ => (height - 1 - y, x)
				};
				Buffer.BlockCopy(pixels, ( ( y * width ) + x ) * channels, result, ( ( ny * nw ) + nx ) * channels,
					channels);
			}
		}

		return (result, nw, nh);
	}

	/// <summary>Axis 0 swaps left and right, axis 1 swaps top and bottom</summary>
	private static byte[] Mirror(byte[] pixels, int width, int height, int channels, int axis)
	{
		var result = new byte[pixels.Length];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var nx = axis == 0 ? width - 1 - x : x;
				var ny = axis == 0 ? y : height - 1 - y;
				Buffer.BlockCopy(pixels, ( ( y * width ) + x ) * channels, result, ( ( ny * width ) + nx ) * channels,
					channels);
			}
		}

		return result;
	}
}
