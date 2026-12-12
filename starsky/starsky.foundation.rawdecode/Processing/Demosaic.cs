using System;

namespace starsky.foundation.rawdecode.Processing;

internal static class Demosaic
{
	/// <summary>Largest window (as a radius) searched for a missing colour</summary>
	private const int MaxRadius = 3;

	/// <summary>
	///     Bilinear interpolation: every missing channel is the mean of the nearest neighbours of
	///     that colour. Bayer always has each colour within the 3x3 window; X-Trans sometimes needs a
	///     larger one. Input must already be black-subtracted and white balanced.
	/// </summary>
	public static ushort[] Bilinear(ushort[] mosaic, int width, int height, byte[] cfa)
	{
		var layout = new Layout(mosaic, width, height, cfa, CfaLayout.Period(cfa));
		var rgb = new ushort[width * height * 3];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var own = cfa[CfaLayout.Cell(layout.Period, x, y)];
				var o = ( ( y * width ) + x ) * 3;
				rgb[o + own] = mosaic[( y * width ) + x];
				for ( var c = 0; c < 3; c++ )
				{
					if ( c != own )
					{
						rgb[o + c] = Interpolate(layout, x, y, c);
					}
				}
			}
		}

		return rgb;
	}

	/// <summary>Grows the window until it contains the colour; 0 when it never does</summary>
	private static ushort Interpolate(Layout layout, int x, int y, int colour)
	{
		for ( var radius = 1; radius <= MaxRadius; radius++ )
		{
			var (sum, count) = Average(layout, x, y, radius, colour);
			if ( count > 0 )
			{
				return (ushort) ( sum / count );
			}
		}

		return 0;
	}

	private static (int sum, int count) Average(Layout layout, int x, int y, int radius, int colour)
	{
		var sum = 0;
		var count = 0;
		var yEnd = Math.Min(layout.Height - 1, y + radius);
		var xEnd = Math.Min(layout.Width - 1, x + radius);
		for ( var yy = Math.Max(0, y - radius); yy <= yEnd; yy++ )
		{
			for ( var xx = Math.Max(0, x - radius); xx <= xEnd; xx++ )
			{
				if ( layout.Cfa[CfaLayout.Cell(layout.Period, xx, yy)] == colour )
				{
					sum += layout.Mosaic[( yy * layout.Width ) + xx];
					count++;
				}
			}
		}

		return ( sum, count );
	}

	private readonly record struct Layout(ushort[] Mosaic, int Width, int Height, byte[] Cfa,
		int Period);
}
