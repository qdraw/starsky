using System;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>H.265 8.6.4: inverse DCT/DST, transform skip and the final residual rounding</summary>
internal static class InverseTransform
{
	private static readonly int[] DstMatrix =
	[
		29, 55, 74, 84,
		74, 74, 0, -74,
		84, -29, -74, 55,
		55, -84, 74, -29
	];

	/// <summary>
	///     Distinct magnitudes of the 32x32 matrix: entry m is about 90.5 * cos(m * pi / 64),
	///     hand-tuned by the standard (so it cannot be computed), m = 0 stands for the DC row.
	/// </summary>
	private static readonly int[] Magnitude = BuildMagnitudes();

	/// <summary>transMatrix[k * 32 + n]: basis function k at sample n</summary>
	private static readonly int[] Dct = BuildDct();

	private static int[] BuildMagnitudes()
	{
		var a = new int[33];
		a[0] = 64;
		int[] odd = [90, 90, 88, 85, 82, 78, 73, 67, 61, 54, 46, 38, 31, 22, 13, 4];
		for ( var i = 0; i < odd.Length; i++ )
		{
			a[( 2 * i ) + 1] = odd[i];
		}

		int[] mod2 = [90, 87, 80, 70, 57, 43, 25, 9];
		for ( var i = 0; i < mod2.Length; i++ )
		{
			a[( 4 * i ) + 2] = mod2[i];
		}

		int[] mod4 = [89, 75, 50, 18];
		for ( var i = 0; i < mod4.Length; i++ )
		{
			a[( 8 * i ) + 4] = mod4[i];
		}

		a[8] = 83;
		a[24] = 36;
		a[16] = 64;
		a[32] = 0;
		return a;
	}

	private static int[] BuildDct()
	{
		var matrix = new int[32 * 32];
		for ( var k = 0; k < 32; k++ )
		{
			for ( var n = 0; n < 32; n++ )
			{
				var m = ( k * ( ( 2 * n ) + 1 ) ) % 128;
				if ( m > 64 )
				{
					m = 128 - m;
				}

				// cos(m * pi / 64) is odd around m = 32
				matrix[( k * 32 ) + n] = m > 32 ? -Magnitude[64 - m] : Magnitude[m];
			}
		}

		return matrix;
	}

	/// <summary>
	///     Turns scaled coefficients (row-major, <c>[y * size + x]</c>) into residuals in place of
	///     <paramref name="residual" />.
	/// </summary>
	public static void Apply(int[] coefficients, int log2, bool useDst, bool transformSkip,
		int bitDepth, int[] residual, int[] scratch)
	{
		var size = 1 << log2;
		var bdShift = 20 - bitDepth;
		var rounding = 1 << ( bdShift - 1 );
		var count = size * size;

		if ( transformSkip )
		{
			var tsShift = 5 + log2;
			for ( var i = 0; i < count; i++ )
			{
				residual[i] = ( ( coefficients[i] << tsShift ) + rounding ) >> bdShift;
			}

			return;
		}

		var (maxRow, maxCol) = LastNonZero(coefficients, size);
		if ( maxRow < 0 )
		{
			Array.Clear(residual, 0, count);
			return;
		}

		var step = 32 >> log2;
		ColumnStage(coefficients, size, useDst, step, maxRow, maxCol, scratch);
		RowStage(scratch, size, useDst, step, maxCol, bdShift, residual);
	}

	/// <summary>Highest row and column holding a coefficient, so empty parts of the block are skipped; -1 when all zero</summary>
	private static (int Row, int Col) LastNonZero(int[] coefficients, int size)
	{
		var maxRow = -1;
		var maxCol = -1;
		for ( var i = 0; i < size * size; i++ )
		{
			if ( coefficients[i] != 0 )
			{
				maxRow = Math.Max(maxRow, i / size);
				maxCol = Math.Max(maxCol, i % size);
			}
		}

		return (maxRow, maxCol);
	}

	/// <summary>First stage: columns, clipped to 16 bit after the shift by 7</summary>
	private static void ColumnStage(int[] coefficients, int size, bool useDst, int step, int maxRow, int maxCol,
		int[] scratch)
	{
		for ( var x = 0; x <= maxCol; x++ )
		{
			for ( var y = 0; y < size; y++ )
			{
				long sum = 0;
				for ( var j = 0; j <= maxRow; j++ )
				{
					sum += ( long ) Basis(useDst, step, j, y) * coefficients[( j * size ) + x];
				}

				scratch[( y * size ) + x] = ( int ) Math.Clamp(( sum + 64 ) >> 7, -32768, 32767);
			}
		}
	}

	private static void RowStage(int[] scratch, int size, bool useDst, int step, int maxCol, int bdShift,
		int[] residual)
	{
		var rounding = 1 << ( bdShift - 1 );
		for ( var y = 0; y < size; y++ )
		{
			for ( var x = 0; x < size; x++ )
			{
				long sum = 0;
				for ( var j = 0; j <= maxCol; j++ )
				{
					sum += ( long ) Basis(useDst, step, j, x) * scratch[( y * size ) + j];
				}

				residual[( y * size ) + x] = ( int ) ( ( sum + rounding ) >> bdShift );
			}
		}
	}

	private static int Basis(bool dst, int step, int frequency, int sample)
	{
		return dst ? DstMatrix[( frequency * 4 ) + sample] : Dct[( frequency * step * 32 ) + sample];
	}
}
