using System;
using starsky.foundation.rawdecode.Models;

namespace starsky.foundation.rawdecode.Processing;

/// <summary>Black level, white balance, demosaic, camera to sRGB matrix and gamma</summary>
public static class RawRenderer
{
	private static readonly double[] XyzToSrgbD65 =
	[
		3.2406, -1.5372, -0.4986,
		-0.9689, 1.8758, 0.0415,
		0.0557, -0.2040, 1.0570
	];

	/// <param name="raw">decoded sensor data</param>
	/// <param name="useCameraProfiles">
	///     use the built-in colour matrix for cameras whose file has none (CR2, ARW); turned off to
	///     measure raw camera colour when fitting new profiles
	/// </param>
	/// <param name="applyToneCurve">
	///     lift the midtones like a RAW viewer does; off gives plain linear data with an sRGB gamma
	/// </param>
	public static RgbImage Render(RawImage raw, bool useCameraProfiles = true,
		bool applyToneCurve = true)
	{
		var wb = raw.AsShotNeutral != null || raw.ColorMatrix != null || raw.IsDemosaiced
			? WhiteBalanceMultipliers(raw.AsShotNeutral)
			: GrayWorldMultipliers(raw);
		var rgb = raw.IsDemosaiced
			? NormalizeDemosaiced(raw, wb)
			: Demosaic.Bilinear(Normalize(raw, wb), raw.Width, raw.Height, raw.CfaPattern);
		var profile = raw.ColorMatrix == null && useCameraProfiles
			? CameraProfiles.Find(raw.Make, raw.Model)
			: null;
		var matrix = profile != null ? (double[]) profile.Clone() : CameraToSrgb(raw.ColorMatrix, wb);
		var gain = Math.Pow(2, raw.BaselineExposure);
		for ( var i = 0; i < matrix.Length; i++ )
		{
			matrix[i] *= gain;
		}

		var crop = raw.DefaultCrop is { Length: 4 } c
			? ( X: c[0], Y: c[1], W: c[2], H: c[3] )
			: ( X: 0, Y: 0, W: raw.Width, H: raw.Height );
		var pixels = ApplyColor(rgb, raw.Width, crop, matrix, applyToneCurve);
		return Orient(pixels, crop.W, crop.H, raw.Orientation);
	}

	private static double[] WhiteBalanceMultipliers(double[]? neutral)
	{
		if ( neutral is not { Length: 3 } || neutral[0] <= 0 || neutral[1] <= 0 || neutral[2] <= 0 )
		{
			return [1, 1, 1];
		}

		return [neutral[1] / neutral[0], 1, neutral[1] / neutral[2]];
	}

	/// <summary>Fallback when a file has no white balance: assume the scene averages to grey</summary>
	private static double[] GrayWorldMultipliers(RawImage raw)
	{
		var sum = new double[3];
		var count = new long[3];
		var period = CfaLayout.Period(raw.CfaPattern);
		for ( var y = 0; y < raw.Height; y += 2 )
		{
			for ( var x = 0; x < raw.Width; x++ )
			{
				var cell = CfaLayout.Cell(period, x, y);
				var black = raw.BlackLevel[cell];
				var v = ( raw.Mosaic[( y * raw.Width ) + x] - black ) /
						Math.Max(1, raw.WhiteLevel - black);
				var color = raw.CfaPattern[cell];
				sum[color] += Math.Max(0, v);
				count[color]++;
			}
		}

		if ( count[0] == 0 || count[1] == 0 || count[2] == 0 || sum[0] <= 0 || sum[2] <= 0 )
		{
			return [1, 1, 1];
		}

		var mean = new[] { sum[0] / count[0], sum[1] / count[1], sum[2] / count[2] };
		return [Math.Clamp(mean[1] / mean[0], 0.3, 6), 1, Math.Clamp(mean[1] / mean[2], 0.3, 6)];
	}

	private static ushort[] NormalizeDemosaiced(RawImage raw, double[] wb)
	{
		var result = new ushort[raw.Mosaic.Length];
		for ( var i = 0; i < result.Length; i++ )
		{
			var c = i % 3;
			var black = raw.BlackLevel[c];
			var v = ( raw.Mosaic[i] - black ) / Math.Max(1, raw.WhiteLevel - black) * wb[c];
			result[i] = (ushort) Math.Clamp(v * 65535.0, 0, 65535);
		}

		return result;
	}

	private static ushort[] Normalize(RawImage raw, double[] wb)
	{
		var result = new ushort[raw.Mosaic.Length];
		var period = CfaLayout.Period(raw.CfaPattern);
		for ( var y = 0; y < raw.Height; y++ )
		{
			for ( var x = 0; x < raw.Width; x++ )
			{
				var cell = CfaLayout.Cell(period, x, y);
				var black = raw.BlackLevel[cell];
				var range = Math.Max(1, raw.WhiteLevel - black);
				var v = ( raw.Mosaic[( y * raw.Width ) + x] - black ) / range;
				v *= wb[raw.CfaPattern[cell]];
				result[( y * raw.Width ) + x] = (ushort) Math.Clamp(v * 65535.0, 0, 65535);
			}
		}

		return result;
	}

	/// <summary>
	///     sRGB = XYZtoSRGB * inverse(ColorMatrix) * diag(1/wb), rows normalised so white stays white
	/// </summary>
	private static double[] CameraToSrgb(double[]? colorMatrix, double[] wb)
	{
		double[] identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];
		if ( colorMatrix == null )
		{
			return identity;
		}

		var inverse = Invert(colorMatrix);
		if ( inverse == null )
		{
			return identity;
		}

		var camToXyz = Multiply(inverse, [1 / wb[0], 0, 0, 0, 1 / wb[1], 0, 0, 0, 1 / wb[2]]);
		var result = Multiply(XyzToSrgbD65, camToXyz);
		for ( var r = 0; r < 3; r++ )
		{
			var sum = result[r * 3] + result[( r * 3 ) + 1] + result[( r * 3 ) + 2];
			if ( Math.Abs(sum) < 1e-9 )
			{
				return identity;
			}

			for ( var c = 0; c < 3; c++ )
			{
				result[( r * 3 ) + c] /= sum;
			}
		}

		return result;
	}

	/// <summary>Colour converts only the crop rectangle of the demosaiced image</summary>
	private static byte[] ApplyColor(ushort[] rgb, int width,
		( int X, int Y, int W, int H ) crop, double[] m, bool applyToneCurve)
	{
		var gamma = new byte[65536];
		for ( var i = 0; i < gamma.Length; i++ )
		{
			var l = i / 65535.0;
			if ( applyToneCurve )
			{
				l = ToneCurve.Apply(l);
			}

			var s = l <= 0.0031308 ? 12.92 * l : ( 1.055 * Math.Pow(l, 1 / 2.4) ) - 0.055;
			gamma[i] = (byte) Math.Clamp(Math.Round(s * 255), 0, 255);
		}

		var result = new byte[crop.W * crop.H * 3];
		for ( var y = 0; y < crop.H; y++ )
		{
			var src = ( ( ( crop.Y + y ) * width ) + crop.X ) * 3;
			var dst = y * crop.W * 3;
			for ( var x = 0; x < crop.W; x++, src += 3, dst += 3 )
			{
				double r = rgb[src], g = rgb[src + 1], b = rgb[src + 2];
				for ( var c = 0; c < 3; c++ )
				{
					var v = ( m[c * 3] * r ) + ( m[( c * 3 ) + 1] * g ) + ( m[( c * 3 ) + 2] * b );
					result[dst + c] = gamma[(int) Math.Clamp(v, 0, 65535)];
				}
			}
		}

		return result;
	}

	/// <summary>Applies EXIF orientation 1..8 so the result is displayed upright</summary>
	private static RgbImage Orient(byte[] pixels, int width, int height, int orientation)
	{
		if ( orientation == 1 )
		{
			return new RgbImage { Width = width, Height = height, Pixels = pixels };
		}

		var swap = orientation >= 5;
		var outWidth = swap ? height : width;
		var outHeight = swap ? width : height;
		var result = new byte[pixels.Length];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var ( dx, dy ) = orientation switch
				{
					2 => ( width - 1 - x, y ),
					3 => ( width - 1 - x, height - 1 - y ),
					4 => ( x, height - 1 - y ),
					5 => ( y, x ),
					6 => ( height - 1 - y, x ),
					7 => ( height - 1 - y, width - 1 - x ),
					_ => ( y, width - 1 - x )
				};
				Array.Copy(pixels, ( ( y * width ) + x ) * 3, result,
					( ( dy * outWidth ) + dx ) * 3, 3);
			}
		}

		return new RgbImage { Width = outWidth, Height = outHeight, Pixels = result };
	}

	private static double[] Multiply(double[] a, double[] b)
	{
		var r = new double[9];
		for ( var i = 0; i < 3; i++ )
		{
			for ( var j = 0; j < 3; j++ )
			{
				r[( i * 3 ) + j] = ( a[i * 3] * b[j] ) + ( a[( i * 3 ) + 1] * b[3 + j] ) +
								   ( a[( i * 3 ) + 2] * b[6 + j] );
			}
		}

		return r;
	}

	private static double[]? Invert(double[] m)
	{
		var det = ( m[0] * ( ( m[4] * m[8] ) - ( m[5] * m[7] ) ) ) -
				  ( m[1] * ( ( m[3] * m[8] ) - ( m[5] * m[6] ) ) ) +
				  ( m[2] * ( ( m[3] * m[7] ) - ( m[4] * m[6] ) ) );
		if ( Math.Abs(det) < 1e-12 )
		{
			return null;
		}

		var d = 1 / det;
		return
		[
			( ( m[4] * m[8] ) - ( m[5] * m[7] ) ) * d, ( ( m[2] * m[7] ) - ( m[1] * m[8] ) ) * d,
			( ( m[1] * m[5] ) - ( m[2] * m[4] ) ) * d,
			( ( m[5] * m[6] ) - ( m[3] * m[8] ) ) * d, ( ( m[0] * m[8] ) - ( m[2] * m[6] ) ) * d,
			( ( m[2] * m[3] ) - ( m[0] * m[5] ) ) * d,
			( ( m[3] * m[7] ) - ( m[4] * m[6] ) ) * d, ( ( m[1] * m[6] ) - ( m[0] * m[7] ) ) * d,
			( ( m[0] * m[4] ) - ( m[1] * m[3] ) ) * d
		];
	}
}
