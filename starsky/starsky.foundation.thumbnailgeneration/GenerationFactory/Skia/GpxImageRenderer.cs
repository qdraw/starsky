using System;
using System.Collections.Generic;
using SkiaSharp;
using starsky.foundation.readmeta.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

/// <summary>
///     Draws gpx track segments as lines on a white landscape 3:2 image, optionally on top of
///     OpenStreetMap tiles
/// </summary>
public static class GpxImageRenderer
{
	private const float StrokeRatio = 0.012f;

	/// <summary>
	///     Part of the map that is covered with white, so the lines stay readable
	/// </summary>
	private const byte MapWashAlpha = 120;

	internal const string Attribution = "© OpenStreetMap contributors";

	/// <summary>
	///     Draw one line per segment on a white background
	/// </summary>
	/// <param name="segments">list of segments with at least one point</param>
	/// <param name="width">width in pixels, the height is 2/3 of it</param>
	public static SKBitmap Render(List<List<GeoListItem>> segments, int width)
	{
		return Render(segments, GpxMapView.Create(segments, width), null);
	}

	/// <summary>
	///     Draw one line per segment
	/// </summary>
	/// <param name="segments">list of segments with at least one point</param>
	/// <param name="view">position of the tracks on the image</param>
	/// <param name="tiles">png tiles for the map, null for a white background</param>
	/// <returns>bitmap, owned by the caller</returns>
	public static SKBitmap Render(List<List<GeoListItem>> segments, GpxMapView view,
		IReadOnlyDictionary<MapTileKey, byte[]>? tiles)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(view.Width);

		var bitmap = new SKBitmap(view.Width, view.Height);
		using var canvas = new SKCanvas(bitmap);
		canvas.Clear(SKColors.White);

		var hasMap = tiles is { Count: > 0 } && DrawTiles(canvas, view, tiles);
		if ( hasMap )
		{
			DrawAttribution(canvas, view);
		}

		using var paint = new SKPaint
		{
			Color = new SKColor(0x1A, 0x1A, 0x1A),
			IsAntialias = true,
			Style = SKPaintStyle.Stroke,
			StrokeWidth = Math.Max(1f, view.Width * StrokeRatio),
			StrokeCap = SKStrokeCap.Round,
			StrokeJoin = SKStrokeJoin.Round
		};

		foreach ( var segment in segments )
		{
			var builder = new SKPathBuilder();
			var first = true;
			foreach ( var point in segment )
			{
				var x = ( float ) view.ToPixelX(point.Longitude);
				var y = ( float ) view.ToPixelY(point.Latitude);
				if ( first )
				{
					builder.MoveTo(x, y);
					first = false;
					continue;
				}

				builder.LineTo(x, y);
			}

			using var path = builder.Detach();
			canvas.DrawPath(path, paint);
		}

		return bitmap;
	}

	private static bool DrawTiles(SKCanvas canvas, GpxMapView view,
		IReadOnlyDictionary<MapTileKey, byte[]> tiles)
	{
		var tileCount = Math.Pow(2, view.TileZoom);
		var size = ( float ) view.TileSizeInPixels;
		var drawn = false;
		foreach ( var (key, bytes) in tiles )
		{
			using var image = SKImage.FromEncodedData(bytes);
			if ( image == null )
			{
				continue;
			}

			var left = ( float ) ( ( key.X / tileCount - view.LeftWorld ) * view.PixelsPerWorldUnit );
			var top = ( float ) ( ( key.Y / tileCount - view.TopWorld ) * view.PixelsPerWorldUnit );
			canvas.DrawImage(image, new SKRect(left, top, left + size, top + size),
				new SKSamplingOptions(SKFilterMode.Linear));
			drawn = true;
		}

		if ( !drawn )
		{
			return false;
		}

		using var wash = new SKPaint { Color = SKColors.White.WithAlpha(MapWashAlpha) };
		canvas.DrawRect(0, 0, view.Width, view.Height, wash);
		return true;
	}

	/// <summary>
	///     Required by the OpenStreetMap license
	/// </summary>
	private static void DrawAttribution(SKCanvas canvas, GpxMapView view)
	{
		var fontSize = Math.Max(8f, view.Width * 0.018f);
		using var font = new SKFont { Size = fontSize };
		using var textPaint = new SKPaint { Color = new SKColor(0x33, 0x33, 0x33), IsAntialias = true };
		var textWidth = font.MeasureText(Attribution);
		var padding = fontSize * 0.4f;
		using var background = new SKPaint { Color = SKColors.White.WithAlpha(200) };
		canvas.DrawRect(view.Width - textWidth - padding * 2, view.Height - fontSize - padding * 2,
			textWidth + padding * 2, fontSize + padding * 2, background);
		canvas.DrawText(Attribution, view.Width - textWidth - padding,
			view.Height - padding * 1.4f, SKTextAlign.Left, font, textPaint);
	}
}
