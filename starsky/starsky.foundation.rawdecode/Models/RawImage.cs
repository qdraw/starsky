namespace starsky.foundation.rawdecode.Models;

/// <summary>
///     Undeveloped sensor data: one sample per pixel laid out as a colour filter array mosaic.
/// </summary>
public sealed class RawImage
{
	public required int Width { get; init; }
	public required int Height { get; init; }

	/// <summary>
	///     Row-major, <see cref="Width" /> * <see cref="Height" /> samples, or three interleaved
	///     red, green and blue samples per pixel when <see cref="IsDemosaiced" /> is set
	/// </summary>
	public required ushort[] Mosaic { get; init; }

	/// <summary>Linear DNG (ProRAW, scanners): the camera already combined the colour planes</summary>
	public bool IsDemosaiced { get; init; }

	/// <summary>
	///     CFA colours in row-major order, 0 = red, 1 = green, 2 = blue: 4 values for a 2x2 Bayer
	///     pattern or 36 for a 6x6 X-Trans pattern
	/// </summary>
	public required byte[] CfaPattern { get; init; }

	/// <summary>Black level per CFA cell (same order as <see cref="CfaPattern" />)</summary>
	public required double[] BlackLevel { get; init; }

	public required double WhiteLevel { get; init; }

	/// <summary>Camera neutral (the raw RGB values of a white object) or null when unknown</summary>
	public double[]? AsShotNeutral { get; init; }

	/// <summary>Row-major 3x3, maps XYZ (D65 assumed) to camera RGB, or null when unknown</summary>
	public double[]? ColorMatrix { get; init; }

	public string Make { get; init; } = string.Empty;
	public string Model { get; init; } = string.Empty;

	/// <summary>EXIF orientation 1..8; rendering rotates/mirrors the output accordingly</summary>
	public int Orientation { get; init; } = 1;

	/// <summary>Exposure compensation in stops that the camera maker recommends (DNG BaselineExposure)</summary>
	public double BaselineExposure { get; init; }

	/// <summary>x, y, width, height of the recommended crop within the mosaic, or null for all pixels</summary>
	public int[]? DefaultCrop { get; init; }
}
