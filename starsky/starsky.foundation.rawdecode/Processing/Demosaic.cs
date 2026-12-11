namespace starsky.foundation.rawdecode.Processing;

internal static class Demosaic
{
	/// <summary>
	///     Bilinear interpolation: every missing channel is the mean of the nearest neighbours of
	///     that colour. Bayer always has each colour within the 3x3 window; X-Trans sometimes needs a
	///     larger one. Input must already be black-subtracted and white balanced.
	/// </summary>
	public static ushort[] Bilinear(ushort[] mosaic, int width, int height, byte[] cfa)
	{
		var period = CfaLayout.Period(cfa);
		var rgb = new ushort[width * height * 3];
		var sum = new int[3];
		var n = new int[3];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var own = cfa[CfaLayout.Cell(period, x, y)];
				var o = ( ( y * width ) + x ) * 3;
				rgb[o + own] = mosaic[( y * width ) + x];
				for ( var c = 0; c < 3; c++ )
				{
					if ( c == own )
					{
						continue;
					}

					for ( var radius = 1; radius <= 3; radius++ )
					{
						Average(mosaic, width, height, cfa, period, x, y, radius, c, sum, n);
						if ( n[c] > 0 )
						{
							break;
						}
					}

					if ( n[c] > 0 )
					{
						rgb[o + c] = (ushort) ( sum[c] / n[c] );
					}
				}
			}
		}

		return rgb;
	}

	private static void Average(ushort[] mosaic, int width, int height, byte[] cfa, int period,
		int x, int y, int radius, int colour, int[] sum, int[] n)
	{
		sum[colour] = 0;
		n[colour] = 0;
		for ( var yy = System.Math.Max(0, y - radius); yy <= System.Math.Min(height - 1, y + radius);
			 yy++ )
		{
			for ( var xx = System.Math.Max(0, x - radius);
				 xx <= System.Math.Min(width - 1, x + radius); xx++ )
			{
				if ( cfa[CfaLayout.Cell(period, xx, yy)] == colour )
				{
					sum[colour] += mosaic[( yy * width ) + xx];
					n[colour]++;
				}
			}
		}
	}
}
