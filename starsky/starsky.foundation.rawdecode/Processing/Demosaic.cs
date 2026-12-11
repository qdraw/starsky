namespace starsky.foundation.rawdecode.Processing;

internal static class Demosaic
{
	/// <summary>
	///     Bilinear interpolation: every missing channel is the mean of the in-bounds 3x3
	///     neighbours of that colour. Input must already be black-subtracted and white balanced.
	/// </summary>
	public static ushort[] Bilinear(ushort[] mosaic, int width, int height, byte[] cfa)
	{
		var rgb = new ushort[width * height * 3];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var own = cfa[( ( y & 1 ) * 2 ) + ( x & 1 )];
				var o = ( ( y * width ) + x ) * 3;
				rgb[o + own] = mosaic[( y * width ) + x];
				var sum = new int[3];
				var n = new int[3];
				for ( var dy = -1; dy <= 1; dy++ )
				{
					var yy = y + dy;
					if ( yy < 0 || yy >= height )
					{
						continue;
					}

					for ( var dx = -1; dx <= 1; dx++ )
					{
						var xx = x + dx;
						if ( xx < 0 || xx >= width )
						{
							continue;
						}

						var c = cfa[( ( yy & 1 ) * 2 ) + ( xx & 1 )];
						sum[c] += mosaic[( yy * width ) + xx];
						n[c]++;
					}
				}

				for ( var c = 0; c < 3; c++ )
				{
					if ( c != own && n[c] > 0 )
					{
						rgb[o + c] = (ushort) ( sum[c] / n[c] );
					}
				}
			}
		}

		return rgb;
	}
}
