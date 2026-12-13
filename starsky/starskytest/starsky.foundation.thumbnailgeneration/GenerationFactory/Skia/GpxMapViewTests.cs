using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.readmeta.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

[TestClass]
public class GpxMapViewTests
{
	private static List<List<GeoListItem>> Track(double lat, double lon, double span)
	{
		return
		[
			[
				new GeoListItem { Latitude = lat, Longitude = lon },
				new GeoListItem { Latitude = lat + span, Longitude = lon + span }
			]
		];
	}

	[TestMethod]
	public void HeightForWidth_IsTwoThirds()
	{
		Assert.AreEqual(667, GpxMapView.HeightForWidth(1000));
		Assert.AreEqual(1333, GpxMapView.HeightForWidth(2000));
	}

	[TestMethod]
	[DataRow(-180.0, 0.0)]
	[DataRow(0.0, 0.5)]
	[DataRow(180.0, 1.0)]
	public void ToWorldX_KnownValues(double lon, double expectedX)
	{
		Assert.AreEqual(expectedX, GpxMapView.ToWorldX(lon), 1e-9);
	}

	[TestMethod]
	public void ToWorldY_EquatorIsMiddle_NorthIsSmaller()
	{
		Assert.AreEqual(0.5, GpxMapView.ToWorldY(0), 1e-9);
		Assert.IsLessThan(0.5, GpxMapView.ToWorldY(52));
	}

	[TestMethod]
	public void Create_TrackFitsInsideImage()
	{
		var view = GpxMapView.Create(Track(52.0, 5.0, 0.05), 1000);

		foreach ( var p in Track(52.0, 5.0, 0.05)[0] )
		{
			Assert.IsInRange(0, view.Width, view.ToPixelX(p.Longitude));
			Assert.IsInRange(0, view.Height, view.ToPixelY(p.Latitude));
		}
	}

	[TestMethod]
	public void Create_TileCountIsLimited()
	{
		foreach ( var span in new[] { 0.001, 0.01, 0.1, 1, 10, 60 } )
		{
			var view = GpxMapView.Create(Track(20.0, 5.0, span), 2000);
			Assert.IsLessThanOrEqualTo(20, view.GetTiles().Count, $"span {span}");
			Assert.IsGreaterThan(0, view.GetTiles().Count);
		}
	}

	[TestMethod]
	public void Create_SinglePoint_StopsAtMaxZoom()
	{
		var view = GpxMapView.Create(
			[[new GeoListItem { Latitude = 52, Longitude = 5 }]], 1000);

		Assert.AreEqual(GpxMapView.MaxTileZoom, view.TileZoom);
		Assert.IsTrue(view.GetTiles().All(p => p.Zoom == GpxMapView.MaxTileZoom));
	}

	[TestMethod]
	public void Create_NoPoints_DoesNotThrow()
	{
		var view = GpxMapView.Create([], 300);

		Assert.AreEqual(300, view.Width);
		Assert.AreEqual(200, view.Height);
	}
}
