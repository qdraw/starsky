using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SkiaSharp;
using starskytest.FakeMocks;
using starsky.foundation.readmeta.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

[TestClass]
public class GpxImageRendererTests
{
	private static List<GeoListItem> Line(double lat, double lonStart, int count)
	{
		return Enumerable.Range(0, count).Select(i => new GeoListItem
		{
			Latitude = lat + i * 0.0001, Longitude = lonStart + i * 0.0002
		}).ToList();
	}

	private static bool HasNonWhitePixel(SKBitmap bitmap)
	{
		for ( var x = 0; x < bitmap.Width; x++ )
		{
			for ( var y = 0; y < bitmap.Height; y++ )
			{
				if ( bitmap.GetPixel(x, y) != SKColors.White )
				{
					return true;
				}
			}
		}

		return false;
	}

	[TestMethod]
	public void Render_TwoSegments_WhiteCornersAndLinesDrawn()
	{
		using var bitmap = GpxImageRenderer.Render(
			[Line(52.0, 5.0, 20), Line(52.01, 5.01, 20)], 200);

		Assert.AreEqual(133, bitmap.Width);
		Assert.AreEqual(200, bitmap.Height);
		Assert.AreEqual(SKColors.White, bitmap.GetPixel(0, 0));
		Assert.AreEqual(SKColors.White, bitmap.GetPixel(132, 199));
		Assert.IsTrue(HasNonWhitePixel(bitmap));
	}

	[TestMethod]
	public void Render_SinglePoint_DoesNotThrow()
	{
		using var bitmap = GpxImageRenderer.Render(
			[[new GeoListItem { Latitude = 52, Longitude = 5 }]], 100);

		Assert.AreEqual(SKColors.White, bitmap.GetPixel(0, 0));
	}

	[TestMethod]
	public void Render_HorizontalLine_ZeroHeight_DoesNotThrow()
	{
		var points = Enumerable.Range(0, 10).Select(i => new GeoListItem
		{
			Latitude = 52, Longitude = 5 + i * 0.001
		}).ToList();

		using var bitmap = GpxImageRenderer.Render([points], 100);

		Assert.IsTrue(HasNonWhitePixel(bitmap));
	}

	[TestMethod]
	public void Render_NoSegments_AllWhite()
	{
		using var bitmap = GpxImageRenderer.Render([], 50);

		Assert.IsFalse(HasNonWhitePixel(bitmap));
	}

	[TestMethod]
	public void Render_WithTiles_DrawsMapAndLines()
	{
		List<List<GeoListItem>> segments = [Line(52.0, 5.0, 20)];
		var view = GpxMapView.Create(segments, 300);
		var png = FakeIOpenStreetMapTileClient.CreateSolidPng(SKColors.Green);
		var tiles = view.GetTiles().ToDictionary(p => p, _ => png);

		using var bitmap = GpxImageRenderer.Render(segments, view, tiles);

		// green tile washed out with white: not white and still green dominant
		var corner = bitmap.GetPixel(2, 2);
		Assert.AreNotEqual(SKColors.White, corner);
		Assert.IsGreaterThan(corner.Red, corner.Green);
	}

	[TestMethod]
	public void Render_WithCorruptTiles_FallsBackToWhite()
	{
		List<List<GeoListItem>> segments = [Line(52.0, 5.0, 20)];
		var view = GpxMapView.Create(segments, 300);
		var tiles = view.GetTiles().ToDictionary(p => p, _ => new byte[] { 1, 2, 3 });

		using var bitmap = GpxImageRenderer.Render(segments, view, tiles);

		Assert.AreEqual(SKColors.White, bitmap.GetPixel(2, 2));
	}
}
