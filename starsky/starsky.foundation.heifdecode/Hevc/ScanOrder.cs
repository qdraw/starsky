namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Up-right diagonal, horizontal and vertical scans of H.265 6.5.3 to 6.5.5</summary>
internal static class ScanOrder
{
	public const int Diagonal = 0;
	public const int Horizontal = 1;
	public const int Vertical = 2;

	/// <summary>[log2 block size 0..3][scanIdx][position] as x | (y &lt;&lt; 4)</summary>
	private static readonly byte[][][] Tables = Build();

	/// <summary>[log2 block size][scanIdx][y * size + x] gives the scan position</summary>
	private static readonly byte[][][] Inverse = BuildInverse();

	/// <summary>Scan position <paramref name="index" /> as (x, y)</summary>
	public static (int X, int Y) At(int log2Size, int scanIdx, int index)
	{
		var packed = Tables[log2Size][scanIdx][index];
		return ( packed & 15, packed >> 4 );
	}

	public static int PositionOf(int log2Size, int scanIdx, int x, int y)
	{
		return Inverse[log2Size][scanIdx][( y << log2Size ) + x];
	}

	private static byte[][][] Build()
	{
		var tables = new byte[4][][];
		for ( var log2 = 0; log2 < 4; log2++ )
		{
			var size = 1 << log2;
			tables[log2] =
			[
				Diagonal4(size),
				Raster(size, false),
				Raster(size, true)
			];
		}

		return tables;
	}

	private static byte[] Diagonal4(int size)
	{
		var scan = new byte[size * size];
		var i = 0;
		var x = 0;
		var y = 0;
		var stop = false;
		while ( !stop )
		{
			while ( y >= 0 )
			{
				if ( x < size && y < size )
				{
					scan[i++] = ( byte ) ( x | ( y << 4 ) );
				}

				y--;
				x++;
			}

			y = x;
			x = 0;
			stop = i >= size * size;
		}

		return scan;
	}

	private static byte[] Raster(int size, bool vertical)
	{
		var scan = new byte[size * size];
		for ( var i = 0; i < scan.Length; i++ )
		{
			var major = i / size;
			var minor = i % size;
			scan[i] = vertical ? ( byte ) ( major | ( minor << 4 ) ) : ( byte ) ( minor | ( major << 4 ) );
		}

		return scan;
	}

	private static byte[][][] BuildInverse()
	{
		var inverse = new byte[4][][];
		for ( var log2 = 0; log2 < 4; log2++ )
		{
			inverse[log2] = new byte[3][];
			for ( var scan = 0; scan < 3; scan++ )
			{
				var size = 1 << log2;
				inverse[log2][scan] = new byte[size * size];
				for ( var i = 0; i < size * size; i++ )
				{
					var packed = Tables[log2][scan][i];
					inverse[log2][scan][( ( packed >> 4 ) << log2 ) + ( packed & 15 )] = ( byte ) i;
				}
			}
		}

		return inverse;
	}
}
