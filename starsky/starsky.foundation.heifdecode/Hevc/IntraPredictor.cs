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

	/// <summary>Where the predicted block goes: a window into a sample plane</summary>
	public readonly record struct Target(ushort[] Plane, int Stride, int X, int Y)
	{
		public int Index(int dx, int dy) => ( ( Y + dy ) * Stride ) + X + dx;
	}

	/// <summary>Writes the predicted block into the plane</summary>
	public static void Predict(int[] r, int log2, int mode, int cIdx, int bitDepth, Target target)
	{
		var edgeFilters = cIdx == 0 && log2 < 5;
		switch ( mode )
		{
			case 0:
				Planar(r, log2, target);
				break;
			case 1:
				Dc(r, log2, edgeFilters, target);
				break;
			default:
				Angular(r, log2, mode, edgeFilters, bitDepth, target);
				break;
		}
	}

	private static void Planar(int[] r, int log2, Target t)
	{
		var n = 1 << log2;
		var n2 = 2 * n;
		for ( var y = 0; y < n; y++ )
		{
			for ( var x = 0; x < n; x++ )
			{
				var sum = ( ( n - 1 - x ) * r[n2 - 1 - y] ) + ( ( x + 1 ) * r[n2 + 1 + n] ) +
				          ( ( n - 1 - y ) * r[n2 + 1 + x] ) + ( ( y + 1 ) * r[n2 - 1 - n] ) + n;
				t.Plane[t.Index(x, y)] = ( ushort ) ( sum >> ( log2 + 1 ) );
			}
		}
	}

	private static void Dc(int[] r, int log2, bool edgeFilters, Target t)
	{
		var n = 1 << log2;
		var n2 = 2 * n;
		var sum = n;
		for ( var i = 0; i < n; i++ )
		{
			sum += r[n2 - 1 - i] + r[n2 + 1 + i];
		}

		var dc = sum >> ( log2 + 1 );
		for ( var y = 0; y < n; y++ )
		{
			Array.Fill(t.Plane, ( ushort ) dc, t.Index(0, y), n);
		}

		if ( !edgeFilters )
		{
			return;
		}

		t.Plane[t.Index(0, 0)] = ( ushort ) ( ( r[n2 - 1] + ( 2 * dc ) + r[n2 + 1] + 2 ) >> 2 );
		for ( var i = 1; i < n; i++ )
		{
			t.Plane[t.Index(i, 0)] = ( ushort ) ( ( r[n2 + 1 + i] + ( 3 * dc ) + 2 ) >> 2 );
			t.Plane[t.Index(0, i)] = ( ushort ) ( ( r[n2 - 1 - i] + ( 3 * dc ) + 2 ) >> 2 );
		}
	}

	private static void Angular(int[] r, int log2, int mode, bool edgeFilters, int bitDepth, Target t)
	{
		var n = 1 << log2;
		var angle = Angle[mode];
		var vertical = mode >= 18;
		var refs = BuildAngularReferences(r, n, mode, vertical);
		var offset = n; // refs[offset + k] is ref[k] for k in -n..2n

		for ( var a = 0; a < n; a++ ) // a: row for vertical modes, column for horizontal
		{
			var iIdx = ( ( a + 1 ) * angle ) >> 5;
			var iFact = ( ( a + 1 ) * angle ) & 31;
			for ( var b = 0; b < n; b++ )
			{
				var first = refs[offset + b + iIdx + 1];
				var value = iFact == 0
					? first
					: ( ( ( 32 - iFact ) * first ) + ( iFact * refs[offset + b + iIdx + 2] ) + 16 ) >> 5;
				t.Plane[vertical ? t.Index(b, a) : t.Index(a, b)] = ( ushort ) value;
			}
		}

		if ( edgeFilters && mode is 10 or 26 )
		{
			BoundaryFilter(r, n, mode == 26, bitDepth, t);
		}
	}

	/// <summary>The edge column (mode 26) or row (mode 10) is smoothed towards the other reference edge</summary>
	private static void BoundaryFilter(int[] r, int n, bool vertical, int bitDepth, Target t)
	{
		var n2 = 2 * n;
		var max = ( 1 << bitDepth ) - 1;
		for ( var i = 0; i < n; i++ )
		{
			if ( vertical )
			{
				t.Plane[t.Index(0, i)] = ( ushort ) Math.Clamp(r[n2 + 1] + ( ( r[n2 - 1 - i] - r[n2] ) >> 1 ), 0, max);
			}
			else
			{
				t.Plane[t.Index(i, 0)] = ( ushort ) Math.Clamp(r[n2 - 1] + ( ( r[n2 + 1 + i] - r[n2] ) >> 1 ), 0, max);
			}
		}
	}

	/// <summary>ref[k] for k in -n..2n, stored at index n + k (8.4.4.2.6)</summary>
	private static int[] BuildAngularReferences(int[] r, int n, int mode, bool vertical)
	{
		var n2 = 2 * n;
		var angle = Angle[mode];
		var refs = new int[( 3 * n ) + 2];
		var o = n;
		int Left(int y) => r[n2 - 1 - y];
		int Top(int x) => r[n2 + 1 + x];

		refs[o] = r[n2];
		for ( var k = 1; k <= n; k++ )
		{
			refs[o + k] = vertical ? Top(k - 1) : Left(k - 1);
		}

		if ( angle >= 0 )
		{
			for ( var k = n + 1; k <= n2; k++ )
			{
				refs[o + k] = vertical ? Top(k - 1) : Left(k - 1);
			}

			return refs;
		}

		var last = ( n * angle ) >> 5;
		if ( last >= -1 )
		{
			return refs;
		}

		var inv = InvAngle[mode - 11];
		for ( var k = last; k <= -1; k++ )
		{
			var idx = -1 + ( ( ( k * inv ) + 128 ) >> 8 ); // sample index along the other edge
			refs[o + k] = vertical ? Left(idx) : Top(idx);
		}

		return refs;
	}
}
