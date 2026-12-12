using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Tile structure and the raster to tile scan conversion of H.265 6.5.1</summary>
internal sealed class TileLayout
{
	public TileLayout(Sps sps, Pps pps)
	{
		var width = sps.PicWidthInCtbs;
		var height = sps.PicHeightInCtbs;
		Columns = pps.NumTileColumns;
		Rows = pps.NumTileRows;
		if ( Columns > width || Rows > height )
		{
			throw new InvalidDataException("More tiles than CTBs");
		}

		ColumnBoundary = Boundaries(Columns, width, pps.UniformSpacing, pps.ColumnWidthsMinus1);
		RowBoundary = Boundaries(Rows, height, pps.UniformSpacing, pps.RowHeightsMinus1);

		var size = width * height;
		RsToTs = new int[size];
		TsToRs = new int[size];
		TileIdTs = new int[size];
		for ( var rs = 0; rs < size; rs++ )
		{
			var x = rs % width;
			var y = rs / width;
			var tileX = IndexOf(ColumnBoundary, x);
			var tileY = IndexOf(RowBoundary, y);
			var ts = 0;
			for ( var i = 0; i < tileX; i++ )
			{
				ts += ( RowBoundary[tileY + 1] - RowBoundary[tileY] ) *
				      ( ColumnBoundary[i + 1] - ColumnBoundary[i] );
			}

			for ( var j = 0; j < tileY; j++ )
			{
				ts += width * ( RowBoundary[j + 1] - RowBoundary[j] );
			}

			ts += ( ( y - RowBoundary[tileY] ) * ( ColumnBoundary[tileX + 1] - ColumnBoundary[tileX] ) ) +
			      x - ColumnBoundary[tileX];
			RsToTs[rs] = ts;
			TsToRs[ts] = rs;
			TileIdTs[ts] = ( tileY * Columns ) + tileX;
		}
	}

	public int Columns { get; }
	public int Rows { get; }

	/// <summary>colBd of the specification, Columns + 1 entries in CTBs</summary>
	public int[] ColumnBoundary { get; }

	public int[] RowBoundary { get; }
	public int[] RsToTs { get; }
	public int[] TsToRs { get; }
	public int[] TileIdTs { get; }

	public int TileIdRs(int rs) => TileIdTs[RsToTs[rs]];

	/// <summary>First CTB column of the tile that holds this CTB column</summary>
	public int TileStartX(int ctbX) => ColumnBoundary[IndexOf(ColumnBoundary, ctbX)];

	private static int IndexOf(int[] boundaries, int value)
	{
		var index = 0;
		while ( index + 1 < boundaries.Length - 1 && value >= boundaries[index + 1] )
		{
			index++;
		}

		return index;
	}

	private static int[] Boundaries(int count, int total, bool uniform, int[] explicitSizesMinus1)
	{
		var boundary = new int[count + 1];
		for ( var i = 0; i < count; i++ )
		{
			int size;
			if ( uniform )
			{
				size = ( ( ( i + 1 ) * total ) / count ) - ( ( i * total ) / count );
			}
			else if ( i < count - 1 )
			{
				size = explicitSizesMinus1[i] + 1;
			}
			else
			{
				size = total - boundary[i];
			}

			if ( size <= 0 )
			{
				throw new InvalidDataException("Tile sizes do not fit the picture");
			}

			boundary[i + 1] = boundary[i] + size;
		}

		if ( boundary[count] != total )
		{
			throw new InvalidDataException("Tile sizes do not add up to the picture size");
		}

		return boundary;
	}
}
