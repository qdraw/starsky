using System;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     H.265 8.4.4.2: intra sample prediction from the reference samples.
///     The references are one array of 4N+1 samples ordered from the bottom of the left column,
///     up through the corner, and along the top row to the right:
///     <c>left(y) = r[2N-1-y]</c>, <c>corner = r[2N]</c>, <c>top(x) = r[2N+1+x]</c>.
/// </summary>
internal static class IntraPredictor
{
	private static readonly int[] Angle =
	[
		0, 0, 32, 26, 21, 17, 13, 9, 5, 2, 0, -2, -5, -9, -13, -17, -21, -26, -32, -26, -21, -17, -13, -9,
		-5, -2, 0, 2, 5, 9, 13, 17, 21, 26, 32
	];

	// modes 11..25
	private static readonly int[] InvAngle =
	[
		-4096, -1638, -910, -630, -482, -390, -315, -256, -315, -390, -482, -630, -910, -1638, -4096
	];

	/// <summary>8.4.4.2.3 reference sample smoothing, in place</summary>
	public static void Filter(int[] r, int log2, int mode, int cIdx, int bitDepth, bool strongSmoothing)
	{
		var n = 1 << log2;
		if ( mode == 1 || n == 4 )
		{
			return;
		}

		var minDist = Math.Min(Math.Abs(mode - 26), Math.Abs(mode - 10));
		var threshold = n switch { 8 => 7, 16 => 1, _ => 0 };
		if ( minDist <= threshold )
		{
			return;
		}

		var n2 = 2 * n;
		var corner = r[n2];
		var left = r[0]; // left(2N-1)
		var top = r[4 * n];
		if ( strongSmoothing && cIdx == 0 && n == 32 &&
		     Math.Abs(corner + top - ( 2 * r[n2 + n]) ) < ( 1 << ( bitDepth - 5 ) ) &&
		     Math.Abs(corner + left - ( 2 * r[n2 - n]) ) < ( 1 << ( bitDepth - 5 ) ) )
		{
			for ( var i = 0; i < 63; i++ )
			{
				r[n2 - 1 - i] = ( ( ( 63 - i ) * corner ) + ( ( i + 1 ) * left ) + 32 ) >> 6;
				r[n2 + 1 + i] = ( ( ( 63 - i ) * corner ) + ( ( i + 1 ) * top ) + 32 ) >> 6;
			}

			return;
		}

		var previous = r[0];
		for ( var i = 1; i < 4 * n; i++ )
		{
			var current = r[i];
			r[i] = ( previous + ( 2 * current ) + r[i + 1] + 2 ) >> 2;
			previous = current;
		}
	}

	/// <summary>Writes the predicted block into the plane</summary>
	public static void Predict(int[] r, int log2, int mode, int cIdx, int bitDepth, ushort[] plane,
		int stride, int x0, int y0)
	{
		var n = 1 << log2;
		var n2 = 2 * n;
		var max = ( 1 << bitDepth ) - 1;
		var edgeFilters = cIdx == 0 && n < 32;

		int Left(int y) => r[n2 - 1 - y];
		int Top(int x) => r[n2 + 1 + x];

		switch ( mode )
		{
			case 0:
				for ( var y = 0; y < n; y++ )
				{
					for ( var x = 0; x < n; x++ )
					{
						plane[( ( y0 + y ) * stride ) + x0 + x] = ( ushort ) ( ( ( ( n - 1 - x ) * Left(y) ) +
						                                                          ( ( x + 1 ) * Top(n) ) +
						                                                          ( ( n - 1 - y ) * Top(x) ) +
						                                                          ( ( y + 1 ) * Left(n) ) + n ) >>
						                                                        ( log2 + 1 ));
					}
				}

				return;
			case 1:
				var sum = n;
				for ( var i = 0; i < n; i++ )
				{
					sum += Left(i) + Top(i);
				}

				var dc = sum >> ( log2 + 1 );
				for ( var y = 0; y < n; y++ )
				{
					Array.Fill(plane, ( ushort ) dc, ( ( y0 + y ) * stride ) + x0, n);
				}

				if ( edgeFilters )
				{
					plane[( y0 * stride ) + x0] = ( ushort ) ( ( Left(0) + ( 2 * dc ) + Top(0) + 2 ) >> 2 );
					for ( var x = 1; x < n; x++ )
					{
						plane[( y0 * stride ) + x0 + x] = ( ushort ) ( ( Top(x) + ( 3 * dc ) + 2 ) >> 2 );
					}

					for ( var y = 1; y < n; y++ )
					{
						plane[( ( y0 + y ) * stride ) + x0] = ( ushort ) ( ( Left(y) + ( 3 * dc ) + 2 ) >> 2 );
					}
				}

				return;
		}

		var angle = Angle[mode];
		var refs = new int[( 3 * n ) + 2];
		var o = n; // refs[o + k] is ref[k] for k in -n..2n
		var vertical = mode >= 18;
		for ( var k = 0; k <= n; k++ )
		{
			if ( k == 0 )
			{
				refs[o + k] = r[n2];
			}
			else
			{
				refs[o + k] = vertical ? Top(k - 1) : Left(k - 1);
			}
		}

		if ( angle < 0 )
		{
			var last = ( n * angle ) >> 5;
			if ( last < -1 )
			{
				var inv = InvAngle[mode - 11];
				for ( var k = last; k <= -1; k++ )
				{
					var idx = -1 + ( ( ( k * inv ) + 128 ) >> 8 ); // sample index along the other edge
					refs[o + k] = vertical ? Left(idx) : Top(idx);
				}
			}
		}
		else
		{
			for ( var k = n + 1; k <= n2; k++ )
			{
				refs[o + k] = vertical ? Top(k - 1) : Left(k - 1);
			}
		}

		for ( var a = 0; a < n; a++ ) // a: row for vertical modes, column for horizontal
		{
			var iIdx = ( ( a + 1 ) * angle ) >> 5;
			var iFact = ( ( a + 1 ) * angle ) & 31;
			for ( var b = 0; b < n; b++ )
			{
				var value = iFact != 0
					? ( ( ( 32 - iFact ) * refs[o + b + iIdx + 1] ) + ( iFact * refs[o + b + iIdx + 2] ) + 16 ) >> 5
					: refs[o + b + iIdx + 1];
				if ( vertical )
				{
					plane[( ( y0 + a ) * stride ) + x0 + b] = ( ushort ) value;
				}
				else
				{
					plane[( ( y0 + b ) * stride ) + x0 + a] = ( ushort ) value;
				}
			}
		}

		if ( edgeFilters && mode == 26 )
		{
			for ( var y = 0; y < n; y++ )
			{
				plane[( ( y0 + y ) * stride ) + x0] =
					( ushort ) Math.Clamp(Top(0) + ( ( Left(y) - r[n2] ) >> 1 ), 0, max);
			}
		}
		else if ( edgeFilters && mode == 10 )
		{
			for ( var x = 0; x < n; x++ )
			{
				plane[( y0 * stride ) + x0 + x] =
					( ushort ) Math.Clamp(Left(0) + ( ( Top(x) - r[n2] ) >> 1 ), 0, max);
			}
		}
	}
}
