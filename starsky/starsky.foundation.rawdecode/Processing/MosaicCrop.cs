namespace starsky.foundation.rawdecode.Processing;

internal static class MosaicCrop
{
	/// <summary>
	///     True when the window lies inside the image, is at least <paramref name="minSize" /> in
	///     both directions and is smaller than the whole image (so cropping changes something)
	/// </summary>
	public static bool IsSmallerWindow(int left, int top, int width, int height, int imageWidth,
		int imageHeight, int minSize = 1)
	{
		var inside = left >= 0 && top >= 0 && ( ( long ) left + width ) <= imageWidth &&
					 ( ( long ) top + height ) <= imageHeight;
		var big = width >= minSize && height >= minSize;
		return inside && big && ( width != imageWidth || height != imageHeight );
	}

	/// <summary>Black level per cell of a 2x2 pattern, reordered to follow a crop at left, top</summary>
	public static double[] ReorderBlack(double[] black, int left, int top)
	{
		var result = new double[4];
		for ( var r = 0; r < 2; r++ )
		{
			for ( var c = 0; c < 2; c++ )
			{
				result[( r * 2 ) + c] = black[( ( ( top + r ) & 1 ) * 2 ) + ( ( left + c ) & 1 )];
			}
		}

		return result;
	}

	/// <summary>
	///     Copies a rectangle out of a mosaic and shifts the repeating CFA pattern so it still
	///     describes the new top-left pixel.
	/// </summary>
	public static (ushort[] mosaic, byte[] cfa) Crop(ushort[] source, int width, byte[] cfa,
		int left, int top, int newWidth, int newHeight)
	{
		var cropped = new ushort[newWidth * newHeight];
		for ( var y = 0; y < newHeight; y++ )
		{
			System.Array.Copy(source, ( ( top + y ) * width ) + left, cropped, y * newWidth,
				newWidth);
		}

		var period = CfaLayout.Period(cfa);
		var shifted = new byte[cfa.Length];
		for ( var r = 0; r < period; r++ )
		{
			for ( var c = 0; c < period; c++ )
			{
				shifted[( r * period ) + c] = cfa[CfaLayout.Cell(period, left + c, top + r)];
			}
		}

		return (cropped, shifted);
	}

	/// <summary>
	///     Mean value per CFA cell over a rectangle, used to measure optical black. The cell order
	///     matches the CFA pattern of the full (uncropped) mosaic.
	/// </summary>
	public static double[]? MeanPerCell(ushort[] mosaic, int width, int left, int top, int right,
		int bottom)
	{
		var sum = new double[4];
		var count = new long[4];
		for ( var y = top; y < bottom; y++ )
		{
			for ( var x = left; x < right; x++ )
			{
				var cell = ( ( y & 1 ) * 2 ) + ( x & 1 );
				sum[cell] += mosaic[( y * width ) + x];
				count[cell]++;
			}
		}

		var result = new double[4];
		for ( var i = 0; i < 4; i++ )
		{
			if ( count[i] == 0 )
			{
				return null;
			}

			result[i] = sum[i] / count[i];
		}

		return result;
	}
}
