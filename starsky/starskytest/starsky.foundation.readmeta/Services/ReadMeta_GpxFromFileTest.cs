using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Models;
using starsky.foundation.readmeta.ReadMetaHelpers;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.readmeta.Services;

[TestClass]
public sealed class ReadGpxFromFileTest
{
	[TestMethod]
	public async Task ReadGpxFromFileTest_ReturnAfterFirstFieldReadFile_Null()
	{
		var returnItem = await
			new ReadMetaGpx(new FakeIWebLogger())
				.ReadGpxFromFileReturnAfterFirstFieldAsync(null, "/test.gpx");
		Assert.AreEqual(FileIndexItem.ExifStatus.OperationNotSupported,
			returnItem.Status);
		Assert.AreEqual("/test.gpx", returnItem.FilePath);
	}

	[TestMethod]
	public async Task ReadGpxFromFileTest_ReturnAfterFirstFieldReadFile()
	{
		var gpxBytes = CreateAnGpx.Bytes.ToArray();
		var stream = new MemoryStream(gpxBytes);

		var returnItem = await
			new ReadMetaGpx(new FakeIWebLogger())
				.ReadGpxFromFileReturnAfterFirstFieldAsync(stream, "/test.gpx");
		Assert.AreEqual(5.485941, returnItem.Longitude, 0.001);
		Assert.AreEqual(51.809360, returnItem.Latitude, 0.001);
		Assert.AreEqual("_20180905-fietsen-oss", returnItem.Title);
		Assert.AreEqual(7.263, returnItem.LocationAltitude, 0.001);

		DateTime.TryParseExact("2018-09-05T19:31:53Z",
			"yyyy-MM-ddTHH:mm:ssZ",
			CultureInfo.InvariantCulture,
			DateTimeStyles.AdjustToUniversal,
			out var expectDateTime);

		Assert.AreEqual(expectDateTime, returnItem.DateTime);
		Assert.AreEqual("/test.gpx", returnItem.FilePath);
	}

	[TestMethod]
	public async Task
		ReadGpxFromFileTest_ReturnAfterFirstFieldReadFile_Utc_UseLocalFalse()
	{
		var gpxBytes = CreateAnGpx.Bytes.ToArray();
		var stream = new MemoryStream(gpxBytes);

		var returnItem = await new ReadMetaGpx(new FakeIWebLogger())
			.ReadGpxFromFileReturnAfterFirstFieldAsync(stream, "/test.gpx",
				false);
		Assert.AreEqual(5.485941, returnItem.Longitude, 0.001);
		Assert.AreEqual(51.809360, returnItem.Latitude, 0.001);
		Assert.AreEqual("_20180905-fietsen-oss", returnItem.Title);
		Assert.AreEqual(7.263, returnItem.LocationAltitude, 0.001);

		DateTime.TryParseExact("2018-09-05T17:31:53Z",
			"yyyy-MM-ddTHH:mm:ssZ",
			CultureInfo.InvariantCulture,
			DateTimeStyles.AdjustToUniversal,
			out var expectDateTime);
		// gpx is always utc
		Assert.AreEqual(expectDateTime, returnItem.DateTime);
		Assert.AreEqual("/test.gpx", returnItem.FilePath);
	}

	[TestMethod]
	public async Task ReadGpxFromFileTest_NonValidInput()
	{
		var gpxBytes = Array.Empty<byte>();
		var stream = new MemoryStream(gpxBytes);

		var returnItem = await
			new ReadMetaGpx(new FakeIWebLogger())
				.ReadGpxFromFileReturnAfterFirstFieldAsync(stream, "/test.gpx");
		Assert.AreEqual(new DateTime(), returnItem.DateTime);
		Assert.AreEqual("/test.gpx", returnItem.FilePath);
	}

	[TestMethod]
	public async Task ReadGpxFromFileTest_TestFileName()
	{
		var gpxBytes = CreateAnGpx.Bytes.ToArray();
		var stream = new MemoryStream(gpxBytes);

		var returnItem = await
			new ReadMetaGpx(new FakeIWebLogger())
				.ReadGpxFromFileReturnAfterFirstFieldAsync(stream, "/test.gpx");
		Assert.AreEqual("test.gpx", returnItem.FileName);
		Assert.AreEqual("/", returnItem.ParentDirectory);
	}

	[TestMethod]
	public async Task ReadGpxFromFileTest_ReadFile()
	{
		var gpxBytes = CreateAnGpx.Bytes.ToArray();
		var stream = new MemoryStream(gpxBytes);
		var returnItem = await
			new ReadMetaGpx(new FakeIWebLogger()).ReadGpxFileAsync(stream);
		Assert.AreEqual(5.485941, returnItem.FirstOrDefault()!.Longitude,
			0.001);
		Assert.AreEqual(51.809360, returnItem.FirstOrDefault()!.Latitude,
			0.001);
		DateTime.TryParseExact("2018-09-05T17:31:53Z",
			"yyyy-MM-ddTHH:mm:ssZ",
			CultureInfo.InvariantCulture,
			DateTimeStyles.AdjustToUniversal,
			out var expectDateTime);

		// gpx is always utc
		Assert.AreEqual(expectDateTime,
			returnItem.FirstOrDefault()!.DateTime);
		Assert.AreEqual("_20180905-fietsen-oss",
			returnItem.FirstOrDefault()!.Title);
		Assert.AreEqual(7.263, returnItem.FirstOrDefault()!.Altitude,
			0.001);
	}

	[TestMethod]
	public async Task ReadGpxFileAsync_UndeclaredExtensionPrefix_StillReadsTrackPoints()
	{
		// TrailTrackr/Komoot style: gpxtpx: is used but never declared
		const string gpx = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
						   "<gpx version=\"1.1\" creator=\"TrailTrackr\" " +
						   "xmlns=\"http://www.topografix.com/GPX/1/1\">" +
						   "<trk><name>Wandeling</name><trkseg>" +
						   "<trkpt lat=\"51.921321\" lon=\"4.469364\"><ele>-0.8</ele>" +
						   "<time>2026-11-09T12:27:22Z</time><extensions>" +
						   "<gpxtpx:TrackPointExtension><gpxtpx:speed>0.888</gpxtpx:speed>" +
						   "</gpxtpx:TrackPointExtension></extensions></trkpt>" +
						   "</trkseg></trk></gpx>";

		var result = await new ReadMetaGpx(new FakeIWebLogger())
			.ReadGpxFileAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(gpx)));

		Assert.HasCount(1, result);
		Assert.AreEqual(51.921321, result[0].Latitude, 0.000001);
		Assert.AreEqual(4.469364, result[0].Longitude, 0.000001);
		Assert.AreEqual(-0.8, result[0].Altitude, 0.001);
		Assert.AreEqual("Wandeling", result[0].Title);
	}

	[TestMethod]
	public async Task ReadGpxFileAsync_DeclaredAndUndeclaredPrefix_StillReadsTrackPoints()
	{
		// foo: is declared, gpxtpx: is not; the declared one must not be treated as undeclared
		const string gpx = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
						   "<gpx version=\"1.1\" creator=\"Test\" " +
						   "xmlns=\"http://www.topografix.com/GPX/1/1\" " +
						   "xmlns:foo=\"http://example.com/foo\">" +
						   "<trk><name>Wandeling</name><trkseg>" +
						   "<trkpt lat=\"51.921321\" lon=\"4.469364\"><ele>-0.8</ele>" +
						   "<time>2026-11-09T12:27:22Z</time><extensions>" +
						   "<foo:bar>1</foo:bar>" +
						   "<gpxtpx:speed>0.888</gpxtpx:speed>" +
						   "</extensions></trkpt>" +
						   "</trkseg></trk></gpx>";

		var result = await new ReadMetaGpx(new FakeIWebLogger())
			.ReadGpxFileAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(gpx)));

		Assert.HasCount(1, result);
		Assert.AreEqual(51.921321, result[0].Latitude, 0.000001);
	}

	[TestMethod]
	public void GetTrkName_NullDoc_ReturnsEmpty()
	{
		var doc = new XmlDocument();
		var namespaceManager = new XmlNamespaceManager(doc.NameTable);

		var result = ReadMetaGpx.GetTrkName(null, namespaceManager);

		Assert.AreEqual(string.Empty, result);
	}

	[TestMethod]
	public void ParseXml_XXETest()
	{
		var xxeExample = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
						 "<!DOCTYPE foo [ <!ENTITY xxe SYSTEM \"file:///etc/passwd\"> ]>" +
						 "<stockCheck><productId>&xxe;</productId></stockCheck>";

		var returnItem = ReadMetaGpx.ParseXml(xxeExample);

		Assert.AreEqual(string.Empty, returnItem.ChildNodes[1]!.InnerText);
	}

	[TestMethod]
	public void ConvertDateTime()
	{
		var result = ReadMetaGpx.ConvertDateTime(DateTime.MinValue,
			true, 0, 0);

		Assert.AreEqual(1, result.Year);
		Assert.AreEqual(1, result.Month);
		Assert.AreEqual(1, result.Day);
	}

	[TestMethod]
	public void ConvertDateTime_SummerTime()
	{
		DateTime.TryParseExact("2022-09-05T17:31:53Z",
			"yyyy-MM-ddTHH:mm:ssZ",
			CultureInfo.InvariantCulture,
			DateTimeStyles.AdjustToUniversal,
			out var expectDateTime);

		var result = ReadMetaGpx.ConvertDateTime(expectDateTime,
			true, 52.373882, 4.891711);

		Assert.AreEqual(19, result.Hour);
		Assert.AreEqual(31, result.Minute);
		Assert.AreEqual(53, result.Second);
	}

	[TestMethod]
	public void ConvertDateTime_WinterTime()
	{
		DateTime.TryParseExact("2022-11-05T17:31:53Z",
			"yyyy-MM-ddTHH:mm:ssZ",
			CultureInfo.InvariantCulture,
			DateTimeStyles.AdjustToUniversal,
			out var expectDateTime);

		var result = ReadMetaGpx.ConvertDateTime(expectDateTime,
			true, 52.373882, 4.891711);

		Assert.AreEqual(18, result.Hour);
		Assert.AreEqual(31, result.Minute);
		Assert.AreEqual(53, result.Second);
	}

	[TestMethod]
	public async Task ReadGpxFromFileTest_FractionalSeconds()
	{
		const string gpx = """
		                   <?xml version='1.0' encoding='UTF-8'?>
		                   <gpx version="1.1" xmlns="http://www.topografix.com/GPX/1/1">
		                     <trk><name>Wandeling</name><trkseg>
		                       <trkpt lat="51.921321" lon="4.469364"><ele>-0.76</ele>
		                         <time>2026-11-09T12:27:22.001Z</time></trkpt>
		                     </trkseg></trk>
		                   </gpx>
		                   """;
		var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(gpx));

		var returnItem = await new ReadMetaGpx(new FakeIWebLogger())
			.ReadGpxFromFileReturnAfterFirstFieldAsync(stream, "/test.gpx", false);

		Assert.AreEqual(new DateTime(2026, 11, 9, 12, 27, 22, DateTimeKind.Utc).Date,
			returnItem.DateTime.Date);
		Assert.AreEqual(12, returnItem.DateTime.Hour);
		Assert.AreEqual(27, returnItem.DateTime.Minute);
		Assert.AreEqual(22, returnItem.DateTime.Second);
	}

	[TestMethod]
	public async Task ReadGpxSegmentsAsync_TwoSegments_ReturnsTwoLists()
	{
		const string xml = "<gpx xmlns=\"http://www.topografix.com/GPX/1/1\"><trk>" +
						   "<trkseg><trkpt lat=\"52.1\" lon=\"5.1\"/><trkpt lat=\"52.2\" lon=\"5.2\"/></trkseg>" +
						   "<trkseg><trkpt lat=\"53.1\" lon=\"6.1\"/></trkseg>" +
						   "<trkseg/></trk></gpx>";

		var result = await new ReadMetaGpx(new FakeIWebLogger())
			.ReadGpxSegmentsAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)));

		Assert.HasCount(2, result);
		Assert.HasCount(2, result[0]);
		Assert.HasCount(1, result[1]);
		Assert.AreEqual(53.1, result[1][0].Latitude);
	}

	[TestMethod]
	public async Task ReadGpxSegmentsAsync_InvalidXml_ReturnsEmpty()
	{
		var result = await new ReadMetaGpx(new FakeIWebLogger())
			.ReadGpxSegmentsAsync(new MemoryStream("<gpx"u8.ToArray()));

		Assert.IsEmpty(result);
	}
}
