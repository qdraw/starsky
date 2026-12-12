namespace starsky.foundation.rawdecode.Models;

/// <summary>8-bit sRGB, interleaved R,G,B</summary>
public sealed class RgbImage
{
	public required int Width { get; init; }
	public required int Height { get; init; }
	public required byte[] Pixels { get; init; }
}
