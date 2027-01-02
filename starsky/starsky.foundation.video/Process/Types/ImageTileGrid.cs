namespace starsky.foundation.video.Process.Types;

/// <summary>
///     Layout of a still image that is stored as a grid of equally sized tiles (large AVIF files).
///     Every tile is a separate video stream, in row-major order
/// </summary>
/// <param name="Columns">tiles next to each other</param>
/// <param name="Rows">tiles below each other</param>
/// <param name="Width">of the image; the tiles can be larger than that together</param>
/// <param name="Height">of the image</param>
public record ImageTileGrid(int Columns, int Rows, int Width, int Height)
{
	/// <summary>
	///     Limits the command line length, also for a hostile file
	/// </summary>
	public const int MaxTiles = 256;

	public int Count => Columns * Rows;

	/// <summary>
	///     Grid that is needed to get from one decoded tile to the full image,
	///     null when the decoded frame is already the full image (or the layout is not usable)
	/// </summary>
	public static ImageTileGrid? FromTileSize(int width, int height, int tileWidth,
		int tileHeight)
	{
		if ( width <= 0 || height <= 0 || tileWidth <= 0 || tileHeight <= 0 ||
			 // area instead of sides: a rotated frame has them swapped
			 ( long ) tileWidth * tileHeight >= ( long ) width * height )
		{
			return null;
		}

		var columns = ( width + tileWidth - 1 ) / tileWidth;
		var rows = ( height + tileHeight - 1 ) / tileHeight;
		return ( long ) columns * rows > MaxTiles
			? null
			: new ImageTileGrid(columns, rows, width, height);
	}

	/// <summary>
	///     Older ffmpeg versions (e.g. 8.0) do not put the tiles together on their own
	/// </summary>
	public string ToFfmpegArguments()
	{
		var inputs = string.Concat(Enumerable.Range(0, Count).Select(i => $"[0:v:{i}]"));
		return $"-filter_complex \"{inputs}xstack=inputs={Count}:grid={Columns}x{Rows}," +
			   $"crop={Width}:{Height}:0:0[out]\" -map \"[out]\" -frames:v 1";
	}
}
