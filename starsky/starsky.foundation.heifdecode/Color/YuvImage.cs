using System;
using starsky.foundation.heifdecode.Hevc;

namespace starsky.foundation.heifdecode.Color;

/// <summary>How the sample values of a <see cref="YuvImage" /> map to colour</summary>
internal readonly record struct ColourDescription(int MatrixCoefficients, bool FullRange);

/// <summary>Cropped YCbCr planes of a (possibly stitched) image: 4:2:0, 4:2:2 or 4:0:0</summary>
internal sealed class YuvImage
{
	/// <param name="chromaSubHeight">2 for 4:2:0, 1 for 4:2:2 (chroma is always half as wide)</param>
	public YuvImage(int width, int height, bool hasChroma, int bitDepthLuma, int bitDepthChroma,
		int chromaSubHeight = 2)
	{
		ChromaSubHeight = chromaSubHeight;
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
	public int ChromaSubHeight { get; }
	public int ChromaHeight => ( Height + ChromaSubHeight - 1 ) / ChromaSubHeight;
	public ushort[] Y { get; }
	public ushort[]? Cb { get; }
	public ushort[]? Cr { get; }

	/// <summary>Colour description signalled in the bitstream (VUI), if any</summary>
	public ColourDescription? StreamColour { get; init; }

	/// <summary>Applies the conformance window of the SPS</summary>
	public static YuvImage FromFrame(FramePlanes frame, Sps sps)
	{
		var image = new YuvImage(sps.OutputWidth, sps.OutputHeight, frame.Planes.Length == 3,
			frame.BitDepthLuma, frame.BitDepthChroma, sps.SubHeightC)
		{
			StreamColour = ColourOf(sps.Vui)
		};
		image.Place(frame, sps.CropLeft, sps.CropTop, 0, 0, image.Width, image.Height);
		return image;
	}

	private static ColourDescription? ColourOf(Vui? vui)
	{
		if ( vui == null )
		{
			return null;
		}

		var matrix = vui.ColourDescriptionPresent ? vui.MatrixCoefficients : 2;
		return new ColourDescription(matrix, vui.VideoFullRange);
	}

	/// <summary>A position inside a plane: the starting point of a block copy</summary>
	private readonly record struct PlaneWindow(ushort[] Data, int Stride, int X, int Y);

	/// <summary>Copies the window at (srcX, srcY) of the decoded frame (luma samples) to (x, y) of this image</summary>
	private void Place(FramePlanes frame, int srcX, int srcY, int x, int y, int width, int height)
	{
		CopyPlane(new PlaneWindow(frame.Planes[0], frame.Widths[0], srcX, srcY),
			new PlaneWindow(Y, Width, x, y), width, height);
		if ( !HasChroma )
		{
			return;
		}

		var sh = ChromaSubHeight;
		var chromaHeight = ( height + sh - 1 ) / sh;
		CopyPlane(new PlaneWindow(frame.Planes[1], frame.Widths[1], srcX / 2, srcY / sh),
			new PlaneWindow(Cb!, ChromaWidth, x / 2, y / sh), ( width + 1 ) / 2, chromaHeight);
		CopyPlane(new PlaneWindow(frame.Planes[2], frame.Widths[2], srcX / 2, srcY / sh),
			new PlaneWindow(Cr!, ChromaWidth, x / 2, y / sh), ( width + 1 ) / 2, chromaHeight);
	}

	/// <summary>Copies a tile into the image, clipping what lies outside</summary>
	public void Blit(YuvImage tile, int x, int y)
	{
		if ( tile.HasChroma != HasChroma || tile.ChromaSubHeight != ChromaSubHeight || ( x & 1 ) != 0 ||
		     y % ChromaSubHeight != 0 )
		{
			throw new NotSupportedException("Grid tiles with different chroma formats or odd offsets");
		}

		var width = Math.Min(tile.Width, Width - x);
		var height = Math.Min(tile.Height, Height - y);
		if ( width <= 0 || height <= 0 )
		{
			return;
		}

		CopyPlane(new PlaneWindow(tile.Y, tile.Width, 0, 0), new PlaneWindow(Y, Width, x, y), width, height);
		if ( !HasChroma )
		{
			return;
		}

		var sh = ChromaSubHeight;
		CopyPlane(new PlaneWindow(tile.Cb!, tile.ChromaWidth, 0, 0),
			new PlaneWindow(Cb!, ChromaWidth, x / 2, y / sh), ( width + 1 ) / 2, ( height + sh - 1 ) / sh);
		CopyPlane(new PlaneWindow(tile.Cr!, tile.ChromaWidth, 0, 0),
			new PlaneWindow(Cr!, ChromaWidth, x / 2, y / sh), ( width + 1 ) / 2, ( height + sh - 1 ) / sh);
	}

	private static void CopyPlane(PlaneWindow source, PlaneWindow target, int width, int height)
	{
		for ( var row = 0; row < height; row++ )
		{
			Array.Copy(source.Data, ( ( source.Y + row ) * source.Stride ) + source.X, target.Data,
				( ( target.Y + row ) * target.Stride ) + target.X, width);
		}
	}
}
