using System;
using System.Linq;

namespace starsky.foundation.rawdecode.Processing;

/// <summary>
///     Formats without an explicit CFA tag (CR2) have a Bayer phase that differs per camera model.
///     The phase is inferred from the data: green sits on the brighter diagonal. Red and blue are
///     only told apart (with the as-shot white balance) when green is off the usual diagonal; a
///     strongly coloured scene fools that check, so otherwise the common RGGB order is kept.
/// </summary>
internal static class CfaDetector
{
	private static readonly byte[] Grbg = [1, 0, 2, 1];
	private static readonly byte[] Gbrg = [1, 2, 0, 1];

	/// <summary>Returns the detected pattern or null when the evidence is not clear enough</summary>
	public static byte[]? Detect(ushort[] mosaic, int width, int height, double[] black,
		double[]? neutral)
	{
		if ( neutral is not { Length: 3 } || width < 16 || height < 16 )
		{
			return null;
		}

		var m = CellMeans(mosaic, width, height, black);
		if ( !GreenOnFirstDiagonal(m) )
		{
			return null;
		}

		return ChooseOrder(m, neutral);
	}

	/// <summary>Mean black-subtracted value of the four cells of the 2x2 pattern, sampled sparsely</summary>
	private static double[] CellMeans(ushort[] mosaic, int width, int height, double[] black)
	{
		var sum = new double[4];
		var count = 0L;
		for ( var y = 0; y + 1 < height; y += 6 )
		{
			for ( var x = 0; x + 1 < width; x += 6 )
			{
				for ( var cell = 0; cell < 4; cell++ )
				{
					var v = mosaic[( ( y + ( cell >> 1 ) ) * width ) + x + ( cell & 1 )] - black[cell];
					sum[cell] += Math.Max(0, v);
				}

				count++;
			}
		}

		// the sizes were checked by the caller, so at least the first block was visited
		return sum.Select(v => v / count).ToArray();
	}

	/// <summary>
	///     Green sits on the diagonal whose two cells match each other and that is clearly brighter.
	///     Only the case where it is on cells 0 and 3 (GRBG / GBRG) changes the caller's RGGB
	///     assumption; the usual diagonal, or no clear evidence, keeps it.
	/// </summary>
	private static bool GreenOnFirstDiagonal(double[] m)
	{
		double diagA = ( m[0] + m[3] ) / 2, diagB = ( m[1] + m[2] ) / 2;
		var asymA = Math.Abs(m[0] - m[3]) / Math.Max(1, m[0] + m[3]);
		var asymB = Math.Abs(m[1] - m[2]) / Math.Max(1, m[1] + m[2]);
		if ( diagB > diagA * 1.05 && asymB < 0.08 )
		{
			return false;
		}

		return diagA > diagB * 1.2 && asymA < 0.06;
	}

	/// <summary>Red and blue are told apart by which assignment makes the white balance neutral</summary>
	private static byte[]? ChooseOrder(double[] m, double[] neutral)
	{
		var green = ( m[0] + m[3] ) / 2;
		var ( first, second ) = ( m[1], m[2] );
		var gainR = neutral[1] / neutral[0];
		var gainB = neutral[1] / neutral[2];
		if ( first <= 0 || second <= 0 || green <= 0 || gainR <= 0 || gainB <= 0 )
		{
			return null;
		}

		// option 1: first is red, second is blue; option 2: the other way round
		var err1 = Math.Abs(Math.Log(first * gainR / green)) + Math.Abs(Math.Log(second * gainB / green));
		var err2 = Math.Abs(Math.Log(first * gainB / green)) + Math.Abs(Math.Log(second * gainR / green));
		if ( Math.Abs(err1 - err2) < 0.15 )
		{
			return null;
		}

		return err1 < err2 ? Grbg : Gbrg;
	}

	/// <summary>
	///     Highlights that clip leave a spike at the sensor's saturation value. Returns that value
	///     when it is clearly present, otherwise the nominal white level.
	/// </summary>
	public static double DetectWhiteLevel(ushort[] mosaic, double nominal, double[] black)
	{
		var maxValue = mosaic.Length == 0 ? 0 : (int) mosaic.Max();

		if ( maxValue >= nominal || maxValue < nominal * 0.6 )
		{
			return nominal;
		}

		var atMax = (long) mosaic.Count(v => v >= maxValue - 2);

		// at least 0.02% of all samples sit on the maximum: genuine clipping, not a hot pixel
		return atMax * 5000 >= mosaic.Length && maxValue > black[0] ? maxValue : nominal;
	}
}
