using System;
using System.Collections.Generic;
using System.Linq;
using starsky.foundation.readmeta.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

/// <summary>
///     Where the tracks are on the image. Uses Web Mercator ("world" coordinates 0..1), the same
///     projection as the OpenStreetMap tiles, so the lines match the map
/// </summary>
public sealed class GpxMapView
{
	/// <summary>
	///     Height : width of the image (landscape 3:2)
	/// </summary>
	public const double AspectRatio = 2d / 3d;

	public const int MaxTileZoom = 17;
	private const double MarginRatio = 0.08;

	/// <summary>
	///     Tiles are drawn at least this part of the image width, so one image needs at most
	///     5 x 4 tiles
	/// </summary>
	private const double MinTileWidthRatio = 0.25;

	private const double MaxLatitude = 85.0511;

	private GpxMapView(int width, int height, double pixelsPerWorldUnit, double leftWorld,
		double topWorld, int tileZoom)
	{
		Width = width;
		Height = height;
		PixelsPerWorldUnit = pixelsPerWorldUnit;
		LeftWorld = leftWorld;
		TopWorld = topWorld;
		TileZoom = tileZoom;
	}

	public int Width { get; }
	public int Height { get; }
	public double PixelsPerWorldUnit { get; }
	public double LeftWorld { get; }
	public double TopWorld { get; }
	public int TileZoom { get; }

	/// <summary>
	///     Size in pixels of one tile on the image
	/// </summary>
	public double TileSizeInPixels => PixelsPerWorldUnit / Math.Pow(2, TileZoom);

	public static int HeightForWidth(int width)
	{
		return Math.Max(1, ( int ) Math.Round(width * AspectRatio));
	}

	public static double ToWorldX(double longitude)
	{
		return ( longitude + 180d ) / 360d;
	}

	public static double ToWorldY(double latitude)
	{
		var radians = Math.Clamp(latitude, -MaxLatitude, MaxLatitude) * Math.PI / 180d;
		return ( 1d - Math.Log(Math.Tan(radians) + 1d / Math.Cos(radians)) / Math.PI ) / 2d;
	}

	public double ToPixelX(double longitude)
	{
		return ( ToWorldX(longitude) - LeftWorld ) * PixelsPerWorldUnit;
	}

	public double ToPixelY(double latitude)
	{
		return ( ToWorldY(latitude) - TopWorld ) * PixelsPerWorldUnit;
	}

	/// <summary>
	///     Fit all points on a landscape 3:2 image
	/// </summary>
	/// <param name="segments">segments with at least one point</param>
	/// <param name="width">width in pixels (long side), the height follows from the ratio</param>
	public static GpxMapView Create(List<List<GeoListItem>> segments, int width)
	{
		var height = HeightForWidth(width);
		var points = segments.SelectMany(p => p).ToList();
		if ( points.Count == 0 )
		{
			return new GpxMapView(width, height, width, 0, 0, 0);
		}

		var xs = points.Select(p => ToWorldX(p.Longitude)).ToList();
		var ys = points.Select(p => ToWorldY(p.Latitude)).ToList();
		var extentX = xs.Max() - xs.Min();
		var extentY = ys.Max() - ys.Min();

		var minTilePixels = width * MinTileWidthRatio;
		// Highest zoom of the tile server; a single point or a tiny track stops here
		var maxPixelsPerWorldUnit = minTilePixels * Math.Pow(2, MaxTileZoom + 1) * 0.999;

		var fit = maxPixelsPerWorldUnit;
		if ( extentX > 0 )
		{
			fit = Math.Min(fit, width * ( 1 - 2 * MarginRatio ) / extentX);
		}

		if ( extentY > 0 )
		{
			fit = Math.Min(fit, height * ( 1 - 2 * MarginRatio ) / extentY);
		}

		var zoom = ( int ) Math.Floor(Math.Log2(fit / minTilePixels));
		zoom = Math.Clamp(zoom, 0, MaxTileZoom);

		var centerX = ( xs.Max() + xs.Min() ) / 2;
		var centerY = ( ys.Max() + ys.Min() ) / 2;
		return new GpxMapView(width, height, fit, centerX - width / 2d / fit,
			centerY - height / 2d / fit, zoom);
	}

	/// <summary>
	///     The tiles that are visible, tiles outside of the world are left out
	/// </summary>
	public List<MapTileKey> GetTiles()
	{
		var count = 1 << TileZoom;
		var firstX = ( int ) Math.Floor(LeftWorld * count);
		var lastX = ( int ) Math.Floor(( LeftWorld + Width / PixelsPerWorldUnit ) * count);
		var firstY = ( int ) Math.Floor(TopWorld * count);
		var lastY = ( int ) Math.Floor(( TopWorld + Height / PixelsPerWorldUnit ) * count);

		var tiles = new List<MapTileKey>();
		for ( var x = Math.Max(0, firstX); x <= Math.Min(count - 1, lastX); x++ )
		{
			for ( var y = Math.Max(0, firstY); y <= Math.Min(count - 1, lastY); y++ )
			{
				tiles.Add(new MapTileKey(TileZoom, x, y));
			}
		}

		return tiles;
	}
}
