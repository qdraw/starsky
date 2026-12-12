using System;
using System.Linq;
using System.Threading.Tasks;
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
		// A mosaic is interpolated one row at a time while it is colour converted
		var normalized = raw.IsDemosaiced ? NormalizeDemosaiced(raw, wb) : Normalize(raw, wb);
		var plan = raw.IsDemosaiced
			? null
			: new Demosaic.Plan(normalized, raw.Width, raw.Height, raw.CfaPattern);
		var profile = raw.ColorMatrix == null && useCameraProfiles
			? CameraProfiles.Find(raw.Make, raw.Model)
			: null;
		var matrix = profile != null ? (double[]) profile.Clone() : CameraToSrgb(raw.ColorMatrix, wb);
		var gain = Math.Pow(2, raw.BaselineExposure);
		for ( var i = 0; i < matrix.Length; i++ )
		{
			matrix[i] *= gain;
		}

		// A crop outside the frame (corrupt DefaultCrop tags) would index outside the image
		var crop = raw.DefaultCrop is { Length: 4 } c &&
				   c[2] > 0 && c[3] > 0 && c[0] >= 0 && c[1] >= 0 &&
				   ( (long) c[0] + c[2] ) <= raw.Width && ( (long) c[1] + c[3] ) <= raw.Height
			? ( X: c[0], Y: c[1], W: c[2], H: c[3] )
			: ( X: 0, Y: 0, W: raw.Width, H: raw.Height );
		var orientation = raw.Orientation is >= 1 and <= 8 ? raw.Orientation : 1;
		return ApplyColor(normalized, plan, raw.Width, crop, matrix, applyToneCurve, orientation);
	}

	private static double[] WhiteBalanceMultipliers(double[]? neutral)
	{
		if ( neutral is not { Length: 3 } || !( neutral[0] > 0 ) || !( neutral[1] > 0 ) ||
			 !( neutral[2] > 0 ) || neutral.Any(v => !double.IsFinite(v)) )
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
		// Every row: on a Bayer mosaic a single row holds only two of the three colours
		for ( var y = 0; y < raw.Height; y++ )
		{
			RawDeadline.Check();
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
		var range = new double[3];
		for ( var c = 0; c < 3; c++ )
		{
			range[c] = Math.Max(1, raw.WhiteLevel - raw.BlackLevel[c]);
		}

		var rows = raw.Mosaic.Length / 3 / Math.Max(1, raw.Width);
		Parallel.For(0, rows, y =>
		{
			RawDeadline.Check();
			var end = ( y + 1 ) * raw.Width * 3;
			for ( var i = y * raw.Width * 3; i < end; i += 3 )
			{
				for ( var c = 0; c < 3; c++ )
				{
					var v = ( raw.Mosaic[i + c] - raw.BlackLevel[c] ) / range[c] * wb[c];
					result[i + c] = (ushort) Math.Clamp(v * 65535.0, 0, 65535);
				}
			}
		});
		return result;
	}

	private static ushort[] Normalize(RawImage raw, double[] wb)
	{
		var result = new ushort[raw.Mosaic.Length];
		var period = CfaLayout.Period(raw.CfaPattern);
		var cells = period * period;
		var range = new double[cells];
		var gain = new double[cells];
		for ( var k = 0; k < cells; k++ )
		{
			range[k] = Math.Max(1, raw.WhiteLevel - raw.BlackLevel[k]);
			gain[k] = wb[raw.CfaPattern[k]];
		}

		Parallel.For(0, raw.Height, y =>
		{
			RawDeadline.Check();
			for ( var x = 0; x < raw.Width; x++ )
			{
				var cell = CfaLayout.Cell(period, x, y);
				var v = ( raw.Mosaic[( y * raw.Width ) + x] - raw.BlackLevel[cell] ) / range[cell];
				v *= gain[cell];
				result[( y * raw.Width ) + x] = (ushort) Math.Clamp(v * 65535.0, 0, 65535);
			}
		});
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

	/// <summary>
	///     Colour converts only the crop rectangle of the demosaiced image and writes every pixel
	///     at its place for the EXIF orientation (1..8), so the result is displayed upright
	/// </summary>
	private static RgbImage ApplyColor(ushort[] normalized, Demosaic.Plan? plan, int width,
		( int X, int Y, int W, int H ) crop, double[] m, bool applyToneCurve, int orientation)
	{
		var gamma = GammaTable(applyToneCurve);
		var swap = orientation >= 5;
		var outWidth = swap ? crop.H : crop.W;
		var (origin, stepX, stepY) = OrientationSteps(orientation, crop.W, crop.H, outWidth);
		var result = new byte[crop.W * crop.H * 3];
		Parallel.For(0, crop.H, () => new ushort[crop.W * 3], ( y, _, row ) =>
		{
			RawDeadline.Check();
			var rgb = normalized;
			var src = ( ( ( crop.Y + y ) * width ) + crop.X ) * 3;
			if ( plan != null )
			{
				plan.FillRow(crop.Y + y, crop.X, crop.W, row);
				rgb = row;
				src = 0;
			}

			var dst = origin + ( y * stepY );
			for ( var x = 0; x < crop.W; x++, src += 3, dst += stepX )
			{
				double r = rgb[src], g = rgb[src + 1], b = rgb[src + 2];
				var o = dst * 3;
				for ( var c = 0; c < 3; c++ )
				{
					var v = ( m[c * 3] * r ) + ( m[( c * 3 ) + 1] * g ) + ( m[( c * 3 ) + 2] * b );
					result[o + c] = gamma[(int) Math.Clamp(v, 0, 65535)];
				}
			}

			return row;
		}, _ => { });
		return new RgbImage
		{
			Width = outWidth, Height = swap ? crop.W : crop.H, Pixels = result
		};
	}

	private static byte[] GammaTable(bool applyToneCurve)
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

		return gamma;
	}

	/// <summary>
	///     Where pixel (x, y) of the image goes, as a pixel index in the output: origin + x * stepX
	///     + y * stepY
	/// </summary>
	private static (int origin, int stepX, int stepY) OrientationSteps(int orientation, int width,
		int height, int outWidth) =>
		orientation switch
		{
			1 => ( 0, 1, outWidth ),
			2 => ( width - 1, -1, outWidth ),
			3 => ( ( ( height - 1 ) * outWidth ) + width - 1, -1, -outWidth ),
			4 => ( ( height - 1 ) * outWidth, 1, -outWidth ),
			5 => ( 0, outWidth, 1 ),
			6 => ( height - 1, outWidth, -1 ),
			7 => ( ( ( width - 1 ) * outWidth ) + height - 1, -outWidth, -1 ),
			_ => ( ( width - 1 ) * outWidth, -outWidth, 1 )
		};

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
		if ( !double.IsFinite(det) || Math.Abs(det) < 1e-12 )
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
