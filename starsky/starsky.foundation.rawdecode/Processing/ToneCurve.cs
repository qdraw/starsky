using System;

namespace starsky.foundation.rawdecode.Processing;

/// <summary>
///     Global tone curve applied to linear light before the sRGB encoding. Linear sensor data looks
///     dark and flat; this lifts the midtones the way mainstream RAW viewers do. The control points
///     are the pooled median of a reference renderer over the sample cameras (input linear
///     luminance to output linear luminance), joined with a monotone cubic so it never overshoots.
/// </summary>
internal static class ToneCurve
{
	private static readonly double[] X =
	[
		0, 0.0059, 0.0110, 0.0151, 0.0206, 0.0281, 0.0383, 0.0522, 0.0713, 0.0972, 0.1327,
		0.1810, 0.2470, 0.3370, 0.4599, 0.6274, 0.8561, 1
	];

	// Deep shadows stay on the identity line so noise and black level residue are not amplified
	private static readonly double[] Y =
	[
		0, 0.0059, 0.0110, 0.0164, 0.0274, 0.0391, 0.0596, 0.0937, 0.1537, 0.2331, 0.3242,
		0.4202, 0.5459, 0.6738, 0.7873, 0.8783, 0.9293, 1
	];

	private static readonly double[] Slopes = FritschCarlson(X, Y);

	/// <summary>Maps linear light 0..1 to the toned linear light 0..1</summary>
	public static double Apply(double x)
	{
		if ( x <= 0 )
		{
			return 0;
		}

		if ( x >= 1 )
		{
			return 1;
		}

		var k = Array.BinarySearch(X, x);
		if ( k < 0 )
		{
			k = ~k - 1;
		}

		k = Math.Clamp(k, 0, X.Length - 2);
		var h = X[k + 1] - X[k];
		var t = ( x - X[k] ) / h;
		var t2 = t * t;
		var t3 = t2 * t;
		return ( ( ( ( 2 * t3 ) - ( 3 * t2 ) + 1 ) * Y[k] ) +
				 ( ( t3 - ( 2 * t2 ) + t ) * h * Slopes[k] ) +
				 ( ( ( -2 * t3 ) + ( 3 * t2 ) ) * Y[k + 1] ) +
				 ( ( t3 - t2 ) * h * Slopes[k + 1] ) );
	}

	/// <summary>Monotone cubic Hermite tangents (Fritsch-Carlson)</summary>
	internal static double[] FritschCarlson(double[] x, double[] y)
	{
		var n = x.Length;
		var delta = new double[n - 1];
		for ( var k = 0; k < n - 1; k++ )
		{
			delta[k] = ( y[k + 1] - y[k] ) / ( x[k + 1] - x[k] );
		}

		var m = new double[n];
		m[0] = delta[0];
		m[n - 1] = delta[n - 2];
		for ( var k = 1; k < n - 1; k++ )
		{
			if ( delta[k - 1] * delta[k] <= 0 )
			{
				m[k] = 0;
				continue;
			}

			var h0 = x[k] - x[k - 1];
			var h1 = x[k + 1] - x[k];
			var w1 = ( 2 * h1 ) + h0;
			var w2 = h1 + ( 2 * h0 );
			m[k] = ( w1 + w2 ) / ( ( w1 / delta[k - 1] ) + ( w2 / delta[k] ) );
		}

		return m;
	}
}
