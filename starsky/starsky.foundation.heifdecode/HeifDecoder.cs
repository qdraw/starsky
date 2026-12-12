using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using starsky.foundation.heifdecode.Color;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starsky.foundation.heifdecode;

/// <summary>A decoded still image: 8-bit sRGB-like RGB with transformations (crop, rotation, mirror) applied</summary>
public sealed class HeifImage
{
	public required int Width { get; init; }
	public required int Height { get; init; }

	/// <summary>Interleaved R,G,B</summary>
	public required byte[] Rgb { get; init; }

	/// <summary>One byte per pixel when the file has an alpha plane, same size as the image</summary>
	public byte[]? Alpha { get; init; }

	/// <summary>
	///     ICC profile of the file, if any. The pixels are not converted to sRGB: phone files are
	///     usually Display P3, which looks slightly less saturated when shown as sRGB.
	/// </summary>
	public byte[]? IccProfile { get; init; }
}

/// <summary>Decodes the primary image of a HEIF/HEIC file (HEVC intra only, pure managed)</summary>
public static class HeifDecoder
{
	private static readonly string[] AlphaTypes =
	[
		"urn:mpeg:hevc:2015:auxid:1", "urn:mpeg:mpegB:cicp:systems:auxiliary:alpha"
	];

	/// <exception cref="InvalidDataException">Corrupt file</exception>
	/// <exception cref="NotSupportedException">Valid file using features that are not implemented</exception>
	public static HeifImage Decode(byte[] file) => Decode(file, true);

	/// <param name="applyTransforms">false leaves clap, irot and imir to the caller (used to compare with decoders that ignore them)</param>
	internal static HeifImage Decode(byte[] file, bool applyTransforms)
	{
		var container = HeifContainer.Parse(file);
		var primaryId = container.PrimaryItemId ?? throw new InvalidDataException("No primary item");
		var node = container.ResolveImage(primaryId);
		var yuv = DecodeNode(node);
		var colour = ResolveColour(node, yuv);
		var rgb = ColourConverter.ToRgb(yuv, colour);

		var alpha = TryDecodeAlpha(container, primaryId, yuv.Width, yuv.Height);
		var transforms = applyTransforms ? WithExifOrientation(container, node) : [];
		var (pixels, width, height) = ImageTransforms.Apply(rgb, yuv.Width, yuv.Height, 3, transforms);
		if ( alpha != null )
		{
			alpha = ImageTransforms.Apply(alpha, yuv.Width, yuv.Height, 1, transforms).Pixels;
		}

		return new HeifImage
		{
			Width = width,
			Height = height,
			Rgb = pixels,
			Alpha = alpha,
			IccProfile = node.Colour?.IccProfile
		};
	}

	/// <summary>
	///     The spec says irot and imir are the only orientation of a HEIF image, and Exif must be
	///     ignored. Some files (for example from older iPhones or edited with Exif tools) have only the
	///     Exif tag, and Starsky shows those rotated like every other format, so it is used when the
	///     file has no irot or imir of its own. With both, the Exif tag would turn the image twice.
	/// </summary>
	private static List<HeifProperty> WithExifOrientation(HeifContainer container, HeifImageNode node)
	{
		var transforms = new List<HeifProperty>(node.Transforms);
		if ( transforms.Exists(t => t is ImageRotation or ImageMirror) )
		{
			return transforms;
		}

		var exif = container.Items.Values.FirstOrDefault(i => i.Type == "Exif");
		if ( exif == null )
		{
			return transforms;
		}

		int? orientation;
		try
		{
			orientation = ExifOrientation.Parse(container.ReadItemData(exif.Id));
		}
		catch ( InvalidDataException )
		{
			return transforms;
		}

		if ( orientation is > 1 )
		{
			transforms.AddRange(ExifOrientation.ToTransforms(orientation.Value));
		}

		return transforms;
	}

	private static ColourDescription ResolveColour(HeifImageNode node, YuvImage yuv)
	{
		if ( node.Colour is { ColourType: "nclx" } nclx )
		{
			return new ColourDescription(nclx.Matrix, nclx.FullRange);
		}

		return yuv.StreamColour ?? new ColourDescription(2, false);
	}

	private static YuvImage DecodeNode(HeifImageNode node)
	{
		switch ( node )
		{
			case CodedImageNode coded:
				var picture = HevcPicture.Parse(coded);
				if ( picture.Sps.OutputWidth != coded.Width || picture.Sps.OutputHeight != coded.Height )
				{
					// checked before the planes are allocated: a corrupt SPS can ask for gigabytes
					throw new InvalidDataException("The coded size differs from ispe");
				}

				var image = YuvImage.FromFrame(HevcFrameDecoder.Decode(picture), picture.Sps);
				if ( image.Width != coded.Width || image.Height != coded.Height )
				{
					throw new InvalidDataException("The coded size differs from ispe");
				}

				return image;
			case GridImageNode grid:
				return DecodeGrid(grid);
			default:
				throw new NotSupportedException("Overlay images");
		}
	}

	private static YuvImage DecodeGrid(GridImageNode grid)
	{
		// The first tile fixes the format; the others are decoded in parallel straight into the canvas
		var first = DecodeNode(grid.Tiles[0]);
		if ( grid.Width > first.Width * grid.Columns || grid.Height > first.Height * grid.Rows )
		{
			throw new InvalidDataException("The grid is larger than its tiles");
		}

		var canvas = new YuvImage(grid.Width, grid.Height, first.HasChroma, first.BitDepthLuma,
			first.BitDepthChroma, first.ChromaSubHeight) { StreamColour = first.StreamColour };
		canvas.Blit(first, 0, 0);
		try
		{
			DecodeTiles(grid, first, canvas);
		}
		catch ( AggregateException exception ) when ( exception.InnerExceptions.Count > 0 )
		{
			// Parallel.For wraps; keep the documented InvalidData/NotSupported contract
			ExceptionDispatchInfo.Capture(exception.InnerExceptions[0]).Throw();
		}

		return canvas;
	}

	private static void DecodeTiles(GridImageNode grid, YuvImage first, YuvImage canvas)
	{
		Parallel.For(1, grid.Tiles.Count, i =>
		{
			var tile = DecodeNode(grid.Tiles[i]);
			if ( tile.Width != first.Width || tile.Height != first.Height || tile.HasChroma != first.HasChroma ||
			     tile.BitDepthLuma != first.BitDepthLuma || tile.BitDepthChroma != first.BitDepthChroma )
			{
				throw new InvalidDataException("Grid tiles differ in size or format");
			}

			// tiles never overlap, so the writes do not race
			canvas.Blit(tile, ( i % grid.Columns ) * first.Width, ( i / grid.Columns ) * first.Height);
		});
	}

	/// <summary>Alpha is optional: a broken or unsupported alpha plane must not fail the picture</summary>
	private static byte[]? TryDecodeAlpha(HeifContainer container, uint primaryId, int width, int height)
	{
		try
		{
			return DecodeAlpha(container, primaryId, width, height);
		}
		catch ( Exception exception ) when ( exception is InvalidDataException or NotSupportedException
			or AggregateException )
		{
			return null;
		}
	}

	/// <summary>The luma of an alpha auxiliary image, scaled to 8 bit; null when there is none usable</summary>
	private static byte[]? DecodeAlpha(HeifContainer container, uint primaryId, int width, int height)
	{
		var aux = container.GetAuxiliaryImages(primaryId).FirstOrDefault(a => AlphaTypes.Contains(a.AuxType));
		if ( aux.Id == 0 )
		{
			return null;
		}

		var yuv = DecodeNode(container.ResolveImage(aux.Id));
		if ( yuv.Width != width || yuv.Height != height )
		{
			return null;
		}

		var shift = yuv.BitDepthLuma - 8;
		var alpha = new byte[width * height];
		for ( var i = 0; i < alpha.Length; i++ )
		{
			alpha[i] = ( byte ) ( yuv.Y[i] >> shift );
		}

		return alpha;
	}
}
