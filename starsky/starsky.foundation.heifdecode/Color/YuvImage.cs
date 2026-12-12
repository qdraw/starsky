using System;
using starsky.foundation.heifdecode.Hevc;

namespace starsky.foundation.heifdecode.Color;

/// <summary>How the sample values of a <see cref="YuvImage" /> map to colour</summary>
internal readonly record struct ColourDescription(int MatrixCoefficients, bool FullRange);

/// <summary>Cropped YCbCr planes of a (possibly stitched) image, 4:2:0 or 4:0:0</summary>
internal sealed class YuvImage
{
	public YuvImage(int width, int height, bool hasChroma, int bitDepthLuma, int bitDepthChroma)
	{
		Width = width;
		Height = height;
		HasChroma = hasChroma;
		BitDepthLuma = bitDepthLuma;
		BitDepthChroma = bitDepthChroma;
		Y = new ushort[width * height];
		if ( hasChroma )
		{
			Cb = new ushort[ChromaWidth * ChromaHeight];
			Cr = new ushort[ChromaWidth * ChromaHeight];
		}
	}

	public int Width { get; }
	public int Height { get; }
	public bool HasChroma { get; }
	public int BitDepthLuma { get; }
	public int BitDepthChroma { get; }
	public int ChromaWidth => ( Width + 1 ) / 2;
	public int ChromaHeight => ( Height + 1 ) / 2;
	public ushort[] Y { get; }
	public ushort[]? Cb { get; }
	public ushort[]? Cr { get; }

	/// <summary>Colour description signalled in the bitstream (VUI), if any</summary>
	public ColourDescription? StreamColour { get; init; }

	/// <summary>Applies the conformance window of the SPS</summary>
	public static YuvImage FromFrame(FramePlanes frame, Sps sps)
	{
		var image = new YuvImage(sps.OutputWidth, sps.OutputHeight, frame.Planes.Length == 3,
			frame.BitDepthLuma, frame.BitDepthChroma)
		{
			StreamColour = sps.Vui == null
				? null
				: new ColourDescription(sps.Vui.ColourDescriptionPresent ? sps.Vui.MatrixCoefficients : 2,
					sps.Vui.VideoFullRange)
		};
		image.Place(frame, sps.CropLeft, sps.CropTop, 0, 0, image.Width, image.Height);
		return image;
	}

	/// <summary>Copies the window at (srcX, srcY) of the decoded frame (luma samples) to (x, y) of this image</summary>
	private void Place(FramePlanes frame, int srcX, int srcY, int x, int y, int width, int height)
	{
		CopyPlane(frame.Planes[0], frame.Widths[0], srcX, srcY, Y, Width, x, y, width, height);
		if ( HasChroma )
		{
			CopyPlane(frame.Planes[1], frame.Widths[1], srcX / 2, srcY / 2, Cb!, ChromaWidth, x / 2, y / 2,
				( width + 1 ) / 2, ( height + 1 ) / 2);
			CopyPlane(frame.Planes[2], frame.Widths[2], srcX / 2, srcY / 2, Cr!, ChromaWidth, x / 2, y / 2,
				( width + 1 ) / 2, ( height + 1 ) / 2);
		}
	}

	/// <summary>Copies a tile into the image, clipping what lies outside</summary>
	public void Blit(YuvImage tile, int x, int y)
	{
		if ( tile.HasChroma != HasChroma || ( ( x | y ) & 1 ) != 0 )
		{
			throw new NotSupportedException("Grid tiles with different chroma formats or odd offsets");
		}

		var width = Math.Min(tile.Width, Width - x);
		var height = Math.Min(tile.Height, Height - y);
		if ( width <= 0 || height <= 0 )
		{
			return;
		}

		CopyPlane(tile.Y, tile.Width, 0, 0, Y, Width, x, y, width, height);
		if ( HasChroma )
		{
			CopyPlane(tile.Cb!, tile.ChromaWidth, 0, 0, Cb!, ChromaWidth, x / 2, y / 2, ( width + 1 ) / 2,
				( height + 1 ) / 2);
			CopyPlane(tile.Cr!, tile.ChromaWidth, 0, 0, Cr!, ChromaWidth, x / 2, y / 2, ( width + 1 ) / 2,
				( height + 1 ) / 2);
		}
	}

	private static void CopyPlane(ushort[] source, int sourceStride, int sx, int sy, ushort[] target,
		int targetStride, int tx, int ty, int width, int height)
	{
		for ( var row = 0; row < height; row++ )
		{
			Array.Copy(source, ( ( sy + row ) * sourceStride ) + sx, target, ( ( ty + row ) * targetStride ) + tx,
				width);
		}
	}
}
