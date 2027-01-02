using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Iptc;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;
using starsky.foundation.readmeta.ReadMetaHelpers;
using starsky.project.web.Attributes;
using starskytest.FakeCreateAn;
using starskytest.FakeCreateAn.CreateAnImageA330Raw;
using starskytest.FakeCreateAn.CreateAnImageA6600Raw;
using starskytest.FakeCreateAn.CreateAnImageA6700;
using starskytest.FakeCreateAn.CreateAnImageLongDescriptionTitle;
using starskytest.FakeCreateAn.CreateAnImageAvif;
using starskytest.FakeCreateAn.CreateAnImageWebP;
using starskytest.FakeCreateAn.CreateAnQuickTimeMp4;
using starskytest.FakeMocks;
using XmpCore;
using XmpCore.Impl;

namespace starskytest.starsky.foundation.readmeta.Services;

public class MockDirectory : Directory
{
	public MockDirectory(Dictionary<int, string> tagNameMap) : base(tagNameMap)
	{
	}

	public override string Name => string.Empty;

	[ExcludeFromCoverage]
	protected override bool TryGetTagName(int tagType, out string tagName)
	{
		tagName = null!;
		return false;
	}
}

[TestClass]
public sealed class ExifReadTest
{
	[TestMethod]
	public void ExifRead_GetObjectNameNull()
	{
		var t = ReadMetaExif.GetObjectName([new MockDirectory(null!)]);
		Assert.AreEqual(string.Empty, t);
	}

	[TestMethod]
	public void ExifRead_GetObjectNameTest()
	{
		var dir = new IptcDirectory();
		dir.Set(IptcDirectory.TagObjectName, "test");
		var t = ReadMetaExif.GetObjectName([dir]);
		Assert.AreEqual("test", t);
	}

	[TestMethod]
	[ExcludeFromCoverage]
	public void ExifRead_GetCaptionAbstractTest()
	{
		var dir = new IptcDirectory();
		dir.Set(IptcDirectory.TagCaption, "test123");
		var t = ReadMetaExif.GetCaptionAbstract([dir]);
		Assert.AreEqual("test123", t);
	}

	[TestMethod]
	public void ExifRead_GetExifKeywordsSingleTest()
	{
		var dir = new IptcDirectory();
		dir.Set(IptcDirectory.TagKeywords, "test123");
		var t = ReadMetaExif.GetExifKeywords([dir]);

		Assert.AreEqual("test123", t);
	}

	[TestMethod]
	public void ExifRead_GetExifKeywordsMultipleTest()
	{
		var dir = new IptcDirectory();
		dir.Set(IptcDirectory.TagKeywords, "test123;test12");
		var t = ReadMetaExif.GetExifKeywords([dir]);
		Assert.AreEqual("test123, test12", t); //with space
	}

	[TestMethod]
	public void ExifRead_GetExifDateTimeTest()
	{
		var container = new List<Directory>();
		var dir2 = new ExifSubIfdDirectory();
		dir2.Set(IptcDirectory.TagDigitalDateCreated, "20101212");
		dir2.Set(IptcDirectory.TagDigitalTimeCreated, "124135+0000");
		dir2.Set(ExifDirectoryBase.TagDateTimeDigitized, "2010:12:12 12:41:35");
		dir2.Set(ExifDirectoryBase.TagDateTimeOriginal, "2010:12:12 12:41:35");
		dir2.Set(ExifDirectoryBase.TagDateTime, "2010:12:12 12:41:35");
		container.Add(dir2);

		var result =
			new ReadMetaExif(null!, null!, new FakeIWebLogger()).GetExifDateTime(container);
		var expectedExifDateTime =
			new DateTime(2010, 12, 12, 12, 41, 35, DateTimeKind.Local);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_GetExifDateTimeTest_TagDateTimeOriginal()
	{
		var container = new List<Directory>();
		var dir2 = new ExifSubIfdDirectory();
		dir2.Set(ExifDirectoryBase.TagDateTimeOriginal, "2010:12:12 12:41:35");
		container.Add(dir2);

		var result =
			new ReadMetaExif(null!, null!, new FakeIWebLogger()).GetExifDateTime(container);
		var expectedExifDateTime =
			new DateTime(2010, 12, 12, 12, 41, 35, DateTimeKind.Local);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_GetExifDateTimeTest_QuickTimeMovieHeaderDirectory_SetUtc()
	{
		var orgCulture =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var container = new List<Directory>();
		var dir2 = new QuickTimeMovieHeaderDirectory();
		dir2.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");
		container.Add(dir2);

		var result =
			new ReadMetaExif(null!,
				new AppSettings
				{
					VideoUseLocalTime =
						[new("test", "test")],
					CameraTimeZone = "Europe/London"
				}, null!).GetExifDateTime(container, new CameraMakeModel("test", "test"));

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 9, 40, 4, DateTimeKind.Local);

		Assert.AreEqual(expectedExifDateTime, result);

		CultureInfo.CurrentCulture = new CultureInfo(orgCulture);
	}

	[TestMethod]
	public void ExifRead_GetExifDateTimeTest_QuickTimeMovieHeaderDirectory_BrandOnly()
	{
		var orgCulture =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var container = new List<Directory>();
		var dir2 = new QuickTimeMovieHeaderDirectory();
		dir2.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");
		container.Add(dir2);

		var result = new ReadMetaExif(null!,
				new AppSettings
				{
					VideoUseLocalTime =
						[new("test", string.Empty)],
					CameraTimeZone = "Europe/London"
				}, new FakeIWebLogger())
			.GetExifDateTime(container, new CameraMakeModel("test", "test"));

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 9, 40, 4, DateTimeKind.Local);

		Assert.AreEqual(expectedExifDateTime, result);

		CultureInfo.CurrentCulture = new CultureInfo(orgCulture);
	}

	[TestMethod]
	[ExcludeFromCoverage]
	public void ExifRead_GetExifDateTimeTest_QuickTimeMovieHeaderDirectory_AssumeLocal()
	{
		var orgCulture =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var container = new List<Directory>();
		var dir2 = new QuickTimeMovieHeaderDirectory();
		dir2.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");
		container.Add(dir2);

		var result = new ReadMetaExif(null!,
			new AppSettings
			{
				VideoUseLocalTime =
					[new("Apple", string.Empty)],
				CameraTimeZone = "Europe/London"
			}, new FakeIWebLogger()).GetExifDateTime(container);

		CultureInfo.CurrentCulture = new CultureInfo(orgCulture);

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 10, 40, 4, DateTimeKind.Local);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	[ExcludeFromCoverage]
	public void ExifRead_GetExifDateTimeTest_GetXmpData()
	{
		var container = new List<Directory>();
		var dir2 = new XmpDirectory();
		dir2.SetXmpMeta(new XmpMeta());
		if ( dir2.XmpMeta == null )
		{
			throw new NullReferenceException(
				"ExifRead_GetExifDateTimeTest_GetXmpData xmpMeta Field");
		}

		dir2.XmpMeta.SetProperty("http://ns.adobe.com/photoshop/1.0/", "photoshop:DateCreated",
			"2020-03-14T14:00:51");
		container.Add(dir2);

		var result =
			new ReadMetaExif(null!, null!, new FakeIWebLogger()).GetExifDateTime(container);
		var expectedExifDateTime =
			new DateTime(2020, 3, 14, 14, 0, 51, DateTimeKind.Local);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ParseSubIfdDateTime_NotInFirstContainer_TagDateTimeOriginal()
	{
		var container = new List<Directory>();

		// for raw the first container does not contain dates
		var dir1 = new ExifSubIfdDirectory();
		container.Add(dir1);

		var dir2 = new ExifSubIfdDirectory();
		dir2.Set(ExifDirectoryBase.TagDateTimeOriginal, "2022:02:02 20:22:02");
		container.Add(dir2);
		var provider = CultureInfo.InvariantCulture;

		var result = ReadMetaExif.ParseSubIfdDateTime(container, provider);
		Assert.AreEqual(new DateTime(2022, 02, 02, 20, 22, 02, DateTimeKind.Local),
			result);
	}

	[TestMethod]
	public void ParseSubIfdDateTime_NotInFirstContainer_TagDateTimeDigitized()
	{
		var container = new List<Directory>();

		// for raw the first container does not contain dates
		var dir1 = new ExifSubIfdDirectory();
		container.Add(dir1);

		var dir2 = new ExifSubIfdDirectory();
		dir2.Set(ExifDirectoryBase.TagDateTimeDigitized, "2022:02:02 20:22:02");
		container.Add(dir2);
		var provider = CultureInfo.InvariantCulture;

		var result = ReadMetaExif.ParseSubIfdDateTime(container, provider);
		Assert.AreEqual(new DateTime(2022, 02, 02, 20, 22, 02, DateTimeKind.Local),
			result);
	}

	[TestMethod]
	public void ParseSubIfdDateTime_NonValidDate()
	{
		var container = new List<Directory>();
		var dir1 = new ExifSubIfdDirectory();
		dir1.Set(ExifDirectoryBase.TagDateTimeOriginal, "test_not_valid_date");
		dir1.Set(ExifDirectoryBase.TagDateTimeDigitized, "test_not_valid_date");

		container.Add(dir1);

		var provider = CultureInfo.InvariantCulture;

		var result = ReadMetaExif.ParseSubIfdDateTime(container, provider);
		Assert.AreEqual(DateTime.MinValue, result);
	}

	[TestMethod]
	public void ParseSubIfdDateTime_Nothing()
	{
		var container = new List<Directory>();
		var dir1 = new ExifSubIfdDirectory();
		container.Add(dir1);

		var provider = CultureInfo.InvariantCulture;

		var result = ReadMetaExif.ParseSubIfdDateTime(container, provider);
		Assert.AreEqual(DateTime.MinValue, result);
	}

	[TestMethod]
	public void ExifRead_ReadExifFromFileTest()
	{
		var newImage = CreateAnImage.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");

		Assert.AreEqual(ColorClassParser.Color.None, item.ColorClass);
		Assert.AreEqual("caption", item.Description);
		Assert.IsFalse(item.IsDirectory);
		Assert.AreEqual("test, sion", item.Tags);
		Assert.AreEqual("title", item.Title);
		Assert.AreEqual(52.308205555500003, item.Latitude, 0.000001);
		Assert.AreEqual(6.1935555554999997, item.Longitude, 0.000001);
		Assert.AreEqual(2, item.ImageHeight);
		Assert.AreEqual(3, item.ImageWidth);
		Assert.AreEqual("Diepenveen", item.LocationCity);
		Assert.AreEqual("Overijssel", item.LocationState);
		Assert.AreEqual("Nederland", item.LocationCountry);
		Assert.AreEqual(6, item.LocationAltitude);
		Assert.AreEqual(100, item.FocalLength);
		Assert.AreEqual(new DateTime(2018, 04, 22, 16, 14, 54, DateTimeKind.Local),
			item.DateTime);

		Assert.AreEqual("Sony|SLT-A58|24-105mm F3.5-4.5|", item.MakeModel);
		Assert.AreEqual("Sony", item.Make);
		Assert.AreEqual("SLT-A58", item.Model);
		Assert.AreEqual("24-105mm F3.5-4.5", item.LensModel);
		Assert.AreEqual(ImageStabilisationType.Unknown, item.ImageStabilisation);
	}

	[TestMethod]
	public void ExifRead_ReadExifFromFileTest_LongDescriptionTitle()
	{
		var newImage = new CreateAnImageLongDescriptionTitle();
		var imageBytes = newImage.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { imageBytes });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");

		Assert.AreEqual(newImage.JsonExpectData?.Description, item.Description);
		Assert.AreEqual(newImage.JsonExpectData?.Tags, item.Tags);
		Assert.AreEqual(newImage.JsonExpectData?.Title, item.Title);
	}

	[TestMethod]
	public void ExifRead_CreateAnImageA6600Raw_ReadExifFromFileTest()
	{
		var newImage = new CreateAnImageA6600Raw().Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.dng"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.dng");

		Assert.AreEqual(ColorClassParser.Color.None, item.ColorClass);
		Assert.AreEqual(string.Empty, item.Description);
		Assert.IsFalse(item.IsDirectory);
		Assert.AreEqual(string.Empty, item.Tags);
		Assert.AreEqual(string.Empty, item.Title);
		Assert.AreEqual(0, item.Latitude, 0.000001);
		Assert.AreEqual(0, item.Longitude, 0.000001);
		Assert.AreEqual(4000, item.ImageHeight);
		Assert.AreEqual(6000, item.ImageWidth);
		Assert.AreEqual(string.Empty, item.LocationCity);
		Assert.AreEqual(string.Empty, item.LocationState);
		Assert.AreEqual(string.Empty, item.LocationCountry);
		Assert.AreEqual(0, item.LocationAltitude);
		Assert.AreEqual(0, item.FocalLength);
		Assert.AreEqual(new DateTime(2024, 11, 7, 14, 05, 35, DateTimeKind.Local),
			item.DateTime);

		Assert.AreEqual("Sony|ILCE-6600|E 18-200mm F3.5-6.3 OSS LE|", item.MakeModel);
		Assert.AreEqual("Sony", item.Make);
		Assert.AreEqual("ILCE-6600", item.Model);
		Assert.AreEqual("E 18-200mm F3.5-6.3 OSS LE", item.LensModel);
		Assert.AreEqual(string.Empty, item.MakeCameraSerial);
		Assert.AreEqual(ImageStabilisationType.On, item.ImageStabilisation);
		Assert.Contains("Dion", item.Artist ?? string.Empty);
	}

	[TestMethod]
	public void ExifRead_CreateAnImageA6700_ReadExifFromFileTest()
	{
		var newImage = new CreateAnImageA6700().Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");

		Assert.AreEqual(ColorClassParser.Color.None, item.ColorClass);
		Assert.AreEqual(string.Empty, item.Description);
		Assert.IsFalse(item.IsDirectory);
		Assert.AreEqual("t", item.Tags);
		Assert.AreEqual(string.Empty, item.Title);
		Assert.AreEqual(52.1333222222, item.Latitude, 0.000001);
		Assert.AreEqual(6.0067055555, item.Longitude, 0.000001);
		Assert.AreEqual(1, item.ImageHeight);
		Assert.AreEqual(1, item.ImageWidth);
		Assert.AreEqual("Loenen", item.LocationCity);
		Assert.AreEqual("Gelderland", item.LocationState);
		Assert.AreEqual("Nederland", item.LocationCountry);
		Assert.AreEqual(36, item.LocationAltitude);
		Assert.AreEqual(31, item.FocalLength);
		Assert.AreEqual(new DateTime(2025, 5, 15, 10, 29, 48, DateTimeKind.Local),
			item.DateTime);

		Assert.AreEqual("Sony|ILCE-6700|E 18-200mm F3.5-6.3 OSS LE|02059361", item.MakeModel);
		Assert.AreEqual("Sony", item.Make);
		Assert.AreEqual("ILCE-6700", item.Model);
		Assert.AreEqual("E 18-200mm F3.5-6.3 OSS LE", item.LensModel);
		Assert.AreEqual("02059361", item.MakeCameraSerial);
		Assert.AreEqual(ImageStabilisationType.On, item.ImageStabilisation);
		Assert.Contains("marianne", item.Artist ?? string.Empty);
	}

	[TestMethod]
	public void ExifRead_CreateAnImageA330Raw_ReadExifFromFileTest()
	{
		var newImage = new CreateAnImageA330Raw().Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.dng"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.dng");

		Assert.AreEqual(ColorClassParser.Color.None, item.ColorClass);
		Assert.AreEqual(string.Empty, item.Description);
		Assert.IsFalse(item.IsDirectory);
		Assert.AreEqual(string.Empty, item.Tags);
		Assert.AreEqual(string.Empty, item.Title);
		Assert.AreEqual(0, item.Latitude, 0.000001);
		Assert.AreEqual(0, item.Longitude, 0.000001);
		Assert.AreEqual(2600, item.ImageHeight);
		Assert.AreEqual(3880, item.ImageWidth);
		Assert.AreEqual(string.Empty, item.LocationCity);
		Assert.AreEqual(string.Empty, item.LocationState);
		Assert.AreEqual(string.Empty, item.LocationCountry);
		Assert.AreEqual(0, item.LocationAltitude);
		Assert.AreEqual(0, item.FocalLength);
		Assert.AreEqual(new DateTime(2010, 2, 3, 17, 23, 7, DateTimeKind.Local),
			item.DateTime);

		Assert.AreEqual("Sony|DSLR-A330|Sony DT 18-55mm F3.5-5.6 SAM (SAL1855) or SAM II|",
			item.MakeModel);
		Assert.AreEqual("Sony", item.Make);
		Assert.AreEqual("DSLR-A330", item.Model);
		Assert.AreEqual("Sony DT 18-55mm F3.5-5.6 SAM (SAL1855) or SAM II", item.LensModel);
		Assert.AreEqual(ImageStabilisationType.On, item.ImageStabilisation);
		Assert.Contains("", item.Artist ?? string.Empty);
	}

	[TestMethod]
	public void ExifRead_CreateAnImageAvif_ReadsImageSize()
	{
		var fakeStorage = new FakeIStorage(["/"], ["/test.avif"],
			new List<byte[]> { new CreateAnImageAvif().Bytes.ToArray() });

		var item = new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger())
			.ReadExifFromFile("/test.avif");

		Assert.AreEqual(( ushort ) 64, item.ImageWidth);
		Assert.AreEqual(( ushort ) 48, item.ImageHeight);
	}

	[TestMethod]
	[DataRow(( byte ) 1)]
	[DataRow(( byte ) 3)]
	public void ExifRead_CreateAnImageAvif_Rotated_SwapsImageSize(byte quarterTurns)
	{
		var bytes = new CreateAnImageAvif().Bytes.ToArray();
		var rotationBox = bytes.AsSpan().IndexOf("irot"u8);
		bytes[rotationBox + 4] = quarterTurns;
		var fakeStorage = new FakeIStorage(["/"], ["/test.avif"], new List<byte[]> { bytes });

		var item = new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger())
			.ReadExifFromFile("/test.avif");

		Assert.AreEqual(( ushort ) 48, item.ImageWidth);
		Assert.AreEqual(( ushort ) 64, item.ImageHeight);
	}

	[TestMethod]
	public void ExifRead_CreateAnImageWebP_ReadExifFromFileTest()
	{
		var newImage = new CreateAnImageWebP().Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.webp"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.webp");

		Assert.AreEqual(ColorClassParser.Color.WinnerAlt, item.ColorClass);
		Assert.AreEqual(9, item.Aperture);
		Assert.AreEqual(ColorClassParser.Color.WinnerAlt, item.ColorClass);
		Assert.AreEqual(new DateTime(2024, 11, 6, 17, 14, 2, DateTimeKind.Local), item.DateTime);
		Assert.AreEqual(18, item.FocalLength);
		Assert.AreEqual(0, item.Id);
		Assert.AreEqual(ExtensionRolesHelper.ImageFormat.webp, item.ImageFormat);
		Assert.AreEqual(( ushort ) 1, item.ImageHeight);
		Assert.AreEqual(ImageStabilisationType.Unknown, item.ImageStabilisation);
		Assert.AreEqual(( ushort ) 1, item.ImageWidth);
		Assert.IsFalse(item.IsDirectory);
		Assert.AreEqual(( ushort ) 12800, item.IsoSpeed);
		Assert.AreEqual(50.8646861111, item.Latitude, 0.0000000001);
		Assert.AreEqual("E 18-200mm F3.5-6.3 OSS LE", item.LensModel);
		Assert.AreEqual(69, item.LocationAltitude);
		Assert.AreEqual(string.Empty, item.LocationCity);
		Assert.AreEqual(string.Empty, item.LocationCountry);
		Assert.AreEqual("NLD", item.LocationCountryCode);
		Assert.AreEqual(string.Empty, item.LocationState);
		Assert.AreEqual(5.8325499999, item.Longitude, 0.0000000001);
		Assert.AreEqual("Sony", item.Make);
		Assert.AreEqual("Sony|ILCE-6600|E 18-200mm F3.5-6.3 OSS LE|0", item.MakeModel);
		Assert.AreEqual("ILCE-6600", item.Model);
		Assert.AreEqual(string.Empty, item.MakeCameraSerial);
		Assert.AreEqual(ImageRotation.Rotation.Horizontal, item.Orientation);
		Assert.AreEqual("1/60", item.ShutterSpeed);
		Assert.AreEqual(string.Empty, item.SidecarExtensions);
		Assert.AreEqual("Qdraw 1.0", item.Software);
		Assert.AreEqual("Geulpoort, Valkenburg, Geul, poort, kasteel, kerk", item.Tags);
		Assert.AreEqual("Geulpoort", item.Title);
		Assert.Contains("Dion", item.Artist ?? string.Empty);
	}

	[TestMethod]
	public void ImageStabilisationOn()
	{
		var newImage = CreateAnImageA6600.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");
		Assert.AreEqual(ImageStabilisationType.On, item.ImageStabilisation);
	}

	[TestMethod]
	public void ImageStabilisationOff()
	{
		var newImage = CreateAnImageA58Tamron.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");
		Assert.AreEqual(ImageStabilisationType.Off, item.ImageStabilisation);
	}

	[TestMethod]
	public void LocationCountryCode()
	{
		var newImage = CreateAnImageA6600.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var logger = new FakeIWebLogger();
		var item =
			new ReadMetaExif(fakeStorage, new AppSettings { Verbose = true },
				logger).ReadExifFromFile("/test.jpg");
		Assert.AreEqual("NLD", item.LocationCountryCode);
	}

	[TestMethod]
	public void LocationCountryCode_ListDir()
	{
		const string xmpData = "<?xpacket begin='﻿' id='W5M0MpCehiHzreSzNTczkc9d'?>\n" +
							   "<x:xmpmeta xmlns:x='adobe:ns:meta/' x:xmptk='Image::ExifTool 12.42'>\n" +
							   "<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>\n" +
							   " <rdf:Description rdf:about=''\n" +
							   "  xmlns:Iptc4xmpCore='http://iptc.org/std/Iptc4xmpCore/1.0/xmlns/'>\n" +
							   "  <Iptc4xmpCore:CountryCode>NLD</Iptc4xmpCore:CountryCode>\n" +
							   " </rdf:Description>\n</rdf:RDF>\n" +
							   "</x:xmpmeta>\n<?xpacket end='w'?>";

		var xmpMeta = XmpMetaFactory.ParseFromString(xmpData);

		var properties = xmpMeta.Properties.Any();
		Assert.IsTrue(properties);

		var container = new List<Directory>();
		var dir2 = new XmpDirectory();
		dir2.SetXmpMeta(xmpMeta);
		container.Add(dir2);

		var result = ReadMetaExif.GetLocationCountryCode(container);

		Assert.AreEqual("NLD", result);
	}

	[TestMethod]
	public void LensModelTamRon()
	{
		var newImage = CreateAnImageA58Tamron.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");
		Assert.AreEqual("Tamron or Sigma Lens", item.LensModel);
	}

	[TestMethod]
	public void ExifRead_ReadExifFromFileTest_DeletedTag()
	{
		var newImage = CreateAnImageStatusDeleted.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.jpg"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.jpg");
		Assert.AreEqual(TrashKeyword.TrashKeywordString, item.Tags);
	}

	[TestMethod]
	public void ExifRead_ReadExif_FromPngInFileXMP_FileTest()
	{
		var newImage = CreateAnPng.Bytes.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.png"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.png");

		Assert.AreEqual(ColorClassParser.Color.SuperiorAlt, item.ColorClass);
		Assert.AreEqual("Description", item.Description);
		Assert.IsFalse(item.IsDirectory);
		Assert.AreEqual("tags", item.Tags);
		Assert.AreEqual("title", item.Title);
		Assert.AreEqual(35.0379999999, item.Latitude, 0.000001);
		Assert.AreEqual(-81.0520000001, item.Longitude, 0.000001);
		Assert.AreEqual(1, item.ImageHeight);
		Assert.AreEqual(1, item.ImageWidth);
		Assert.AreEqual("City", item.LocationCity);
		Assert.AreEqual("State", item.LocationState);
		Assert.AreEqual("Country", item.LocationCountry);
		Assert.AreEqual(10, item.LocationAltitude);
		Assert.AreEqual(80, item.FocalLength);
		Assert.AreEqual(new DateTime(2022, 06, 12, 10, 45, 31, DateTimeKind.Local),
			item.DateTime);
	}

	[TestMethod]
	public void ExifRead_GetImageWidthHeight_returnNothing()
	{
		var directory = new List<Directory> { BuildDirectory(new List<object>()) };
		var returnNothing = ReadMetaExif.GetImageWidthHeight(directory, true);
		Assert.AreEqual(0, returnNothing);

		var returnNothingFalse = ReadMetaExif.GetImageWidthHeight(directory, false);
		Assert.AreEqual(0, returnNothingFalse);
	}

	[TestMethod]
	public void ExifRead_ReadExif_FromQuickTimeMp4InFileXMP_FileTest()
	{
		var newImage = CreateAnQuickTimeMp4.Bytes;
		var fakeStorage = new FakeIStorage(["/"],
			["/test.mp4"], new List<byte[]> { newImage.ToArray() });

		var item = new ReadMetaExif(fakeStorage,
			new AppSettings
			{
				VideoUseLocalTime = [new("Apple", "MacbookPro15,1")]
			}, new FakeIWebLogger()).ReadExifFromFile("/test.mp4");

		var date = new DateTime(2020, 03, 29, 13, 10, 07, DateTimeKind.Local);
		Assert.AreEqual(date, item.DateTime);
		Assert.AreEqual(20, item.ImageWidth);
		Assert.AreEqual(20, item.ImageHeight);
		Assert.IsFalse(item.IsDirectory);
	}

	[TestMethod]
	public void ExifRead_ReadExif_FromQuickTimeMp4InFileXMP_FileTest_DutchCulture()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("NL-nl");

		var newImage = CreateAnQuickTimeMp4.Bytes;
		var fakeStorage = new FakeIStorage(["/"],
			["/test.mp4"], new List<byte[]> { newImage.ToArray() });

		var item = new ReadMetaExif(fakeStorage,
			new AppSettings
			{
				VideoUseLocalTime = [new("Apple", "MacbookPro15,1")]
			}, new FakeIWebLogger()).ReadExifFromFile("/test.mp4");

		var date = new DateTime(2020, 03, 29, 13, 10, 07, DateTimeKind.Local);
		Assert.AreEqual(date, item.DateTime);
		Assert.AreEqual(20, item.ImageWidth);
		Assert.AreEqual(20, item.ImageHeight);
		Assert.IsFalse(item.IsDirectory);

		CultureInfo.CurrentCulture = new CultureInfo(currentCultureThreeLetterIsoLanguageName);
	}

	[TestMethod]
	public void ExifRead_ParseQuickTimeDateTime_AssumeUtc_CameraTimeZoneMissing()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		// CameraTimeZone = "Europe/London" is missing

		var fakeStorage = new FakeIStorage();

		var item = new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger());

		var dir = new QuickTimeMovieHeaderDirectory();
		dir.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");

		var result = item.ParseQuickTimeDateTime(new CameraMakeModel(),
			new List<Directory> { dir });

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 9, 40, 4, DateTimeKind.Local);
		CultureInfo.CurrentCulture = new CultureInfo(currentCultureThreeLetterIsoLanguageName);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_ParseQuickTimeDateTime_UseLocalTime()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var fakeStorage = new FakeIStorage();
		var item = new ReadMetaExif(fakeStorage,
			new AppSettings
			{
				VideoUseLocalTime =
					[new("test", "test")],
				CameraTimeZone = "Europe/London"
			}, new FakeIWebLogger());

		var dir = new QuickTimeMovieHeaderDirectory();
		dir.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");

		var result = item.ParseQuickTimeDateTime(new CameraMakeModel("test", "test"),
			new List<Directory> { dir });

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 9, 40, 4, DateTimeKind.Local);
		CultureInfo.CurrentCulture = new CultureInfo(currentCultureThreeLetterIsoLanguageName);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_ParseQuickTimeDateTime_UseLocalTime1_WithTimeZone()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var fakeStorage = new FakeIStorage();
		var item = new ReadMetaExif(fakeStorage,
			new AppSettings
			{
				VideoUseLocalTime = [],
				CameraTimeZone = "Europe/London"
			}, new FakeIWebLogger());

		var dir = new QuickTimeMovieHeaderDirectory();
		dir.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");

		var result = item.ParseQuickTimeDateTime(new CameraMakeModel("test", "test"),
			new List<Directory> { dir });

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 10, 40, 4, DateTimeKind.Local);

		CultureInfo.CurrentCulture = new CultureInfo(currentCultureThreeLetterIsoLanguageName);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_ParseQuickTimeDateTime_UseLocalTime_WithTimeZone_Wrong()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var fakeStorage = new FakeIStorage();
		var item = new ReadMetaExif(fakeStorage,
			new AppSettings
			{
				VideoUseLocalTime = [],
				CameraTimeZone = ""
			}, new FakeIWebLogger());

		var dir = new QuickTimeMovieHeaderDirectory();
		dir.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");

		var result = item.ParseQuickTimeDateTime(new CameraMakeModel("test", "test"),
			new List<Directory> { dir });

		var expectedExifDateTime =
			new DateTime(2011, 10, 11, 9, 40, 4, DateTimeKind.Utc).ToLocalTime();
		CultureInfo.CurrentCulture = new CultureInfo(currentCultureThreeLetterIsoLanguageName);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_ParseQuickTimeDateTime_NoVideoUsedSet()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("EN-us");

		var fakeStorage = new FakeIStorage();
		var item = new ReadMetaExif(fakeStorage,
			new AppSettings { VideoUseLocalTime = null, CameraTimeZone = "" },
			new FakeIWebLogger());

		var dir = new QuickTimeMovieHeaderDirectory();
		dir.Set(QuickTimeMovieHeaderDirectory.TagCreated, "Tue Oct 11 09:40:04 2011");

		var result = item.ParseQuickTimeDateTime(new CameraMakeModel("test", "test"),
			new List<Directory> { dir });

		var expectedExifDateTime = new DateTime(2011, 10, 11,
			9, 40, 4, DateTimeKind.Utc).ToLocalTime();
		CultureInfo.CurrentCulture = new CultureInfo(currentCultureThreeLetterIsoLanguageName);

		Assert.AreEqual(expectedExifDateTime, result);
	}

	[TestMethod]
	public void ExifRead_ReadExif_FromQuickTimeMp4InFileXMP_WithLocation_FileTest_DutchCulture()
	{
		var currentCultureThreeLetterIsoLanguageName =
			CultureInfo.CurrentCulture.ThreeLetterISOLanguageName;
		CultureInfo.CurrentCulture = new CultureInfo("NL-nl");

		var newImage = CreateAnQuickTimeMp4.BytesWithLocation.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.mp4"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.mp4");

		var date = new DateTime(2020, 04, 04, 12, 50, 19, DateTimeKind.Local).ToLocalTime();
		Assert.AreEqual(date, item.DateTime);
		Assert.AreEqual(640, item.ImageWidth);
		Assert.AreEqual(360, item.ImageHeight);

		Assert.AreEqual(52.23829861111111, item.Latitude, 0.001);
		Assert.AreEqual(6.025800238715278, item.Longitude, 0.001);

		Assert.IsFalse(item.IsDirectory);
		CultureInfo.CurrentCulture =
			new CultureInfo(currentCultureThreeLetterIsoLanguageName);
	}

	[TestMethod]
	public void ExifRead_ReadExif_FromQuickTimeMp4InFileXMP_WithLocation_FileTest()
	{
		var newImage = CreateAnQuickTimeMp4.BytesWithLocation.ToArray();
		var fakeStorage = new FakeIStorage(["/"],
			["/test.mp4"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.mp4");

		var date = new DateTime(2020, 04, 04, 12, 50, 19, DateTimeKind.Local).ToLocalTime();
		Assert.AreEqual(date, item.DateTime);
		Assert.AreEqual(640, item.ImageWidth);
		Assert.AreEqual(360, item.ImageHeight);

		Assert.AreEqual(52.23829861111111, item.Latitude, 0.001);
		Assert.AreEqual(6.025800238715278, item.Longitude, 0.001);

		Assert.IsFalse(item.IsDirectory);
	}

	[TestMethod]
	public void ExifRead_DataParsingCorruptFailsData()
	{
		var newImage = CreateAnPng.Bytes.Take(200).ToArray(); // corrupt
		var fakeStorage = new FakeIStorage(["/"],
			["/test.png"], new List<byte[]> { newImage });

		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.png");

		Assert.AreEqual(FileIndexItem.ExifStatus.OperationNotSupported, item.Status);
		Assert.AreEqual(ExtensionRolesHelper.ImageFormat.unknown, item.ImageFormat);
	}

	[TestMethod]
	public void ExifRead_DataParsingCorruptStreamNull()
	{
		var fakeStorage = new FakeIStorage(["/"],
			["/test.png"], new List<byte[]> { null! });
		var item =
			new ReadMetaExif(fakeStorage, null!, new FakeIWebLogger()).ReadExifFromFile(
				"/test.png");
		// streamNull

		Assert.AreEqual(FileIndexItem.ExifStatus.OperationNotSupported, item.Status);
		Assert.AreEqual(FileIndexItem.ExifStatus.OperationNotSupported, item.Status);
	}

	/// <summary>
	///     @see:
	///     https://github.com/drewnoakes/metadata-extractor-dotnet/blob/master/MetadataExtractor.Tests/DirectoryExtensionsTest.cs
	/// </summary>
	/// <param name="values">values to put in</param>
	/// <returns>a mock dir</returns>
	private static MockDirectory BuildDirectory(IEnumerable<object> values)
	{
		var directory = new MockDirectory(null!);

		foreach ( var pair in Enumerable.Range(1, int.MaxValue).Zip(values, Tuple.Create) )
		{
			directory.Set(pair.Item1, pair.Item2);
		}

		return directory;
	}

	// ExifDirectoryBase.TagOrientation
	// "Top, left side (Horizontal / normal)", -- 1
	// "Top, right side (Mirror horizontal)", -- 2
	// "Bottom, right side (Rotate 180)", -- 3
	// "Bottom, left side (Mirror vertical)", -- 4
	// "Left side, top (Mirror horizontal and rotate 270 CW)", -- 5
	// "Right side, top (Rotate 90 CW)", --6
	// "Right side, bottom (Mirror horizontal and rotate 90 CW)", --7
	// "Left side, bottom (Rotate 270 CW)" --8

	[TestMethod]
	public void GetOrientationFromExifItem_1()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 1);
		// "Top, left side (Horizontal / normal)", -- 1

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		Assert.AreEqual(ImageRotation.Rotation.Horizontal, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_2()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 2);

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		// 2 = unsuppored yet
		// "Top, right side (Mirror horizontal)",
		Assert.AreEqual(ImageRotation.Rotation.Horizontal, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_3()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 3);
		// "Bottom, right side (Rotate 180)"
		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		Assert.AreEqual(ImageRotation.Rotation.Rotate180, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_4()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 4);

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		// Bottom, left side (Mirror vertical)
		Assert.AreEqual(ImageRotation.Rotation.Horizontal, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_5()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 5);
		// "Left side, top (Mirror horizontal and rotate 270 CW)",

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		Assert.AreEqual(ImageRotation.Rotation.Horizontal, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_6()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 6);
		// "Right side, top (Rotate 90 CW)", --6

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		Assert.AreEqual(ImageRotation.Rotation.Rotate90Cw, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_7()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 7);
		// "Right side, bottom (Mirror horizontal and rotate 90 CW)", --7

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		Assert.AreEqual(ImageRotation.Rotation.Horizontal, rotation);
	}

	[TestMethod]
	public void GetOrientationFromExifItem_8()
	{
		var dir3 = new ExifIfd0Directory();
		dir3.Set(ExifDirectoryBase.TagOrientation, 8);
		// "Left side, bottom (Rotate 270 CW)") --8

		var rotation = ReadMetaExif.GetOrientationFromExifItem(new List<Directory> { dir3 });
		Assert.AreEqual(ImageRotation.Rotation.Rotate270Cw, rotation);
	}

	[TestMethod]
	public void TestGetXmpGeoData()
	{
		// Arrange

		const string xmpData =
			"<x:xmpmeta xmlns:x='adobe:ns:meta/' x:xmptk='Image::ExifTool 12.56'>\n" +
			"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>\n\n " +
			"<rdf:Description rdf:about=''\n  xmlns:Iptc4xmpCore='http://iptc.org/std/Iptc4xmpCore/1.0/xmlns/'>\n" +
			"  <Iptc4xmpCore:CountryCode>ALB</Iptc4xmpCore:CountryCode>\n </rdf:Description>\n\n" +
			" <rdf:Description rdf:about=''\n  xmlns:exif='http://ns.adobe.com/exif/1.0/'>\n" +
			"  <exif:GPSAltitude>800796/527</exif:GPSAltitude>\n" +
			"  <exif:GPSAltitudeRef>0</exif:GPSAltitudeRef>\n" +
			"  <exif:GPSLatitude>42,27.7005N</exif:GPSLatitude>\n" +
			"  <exif:GPSLongitude>19,52.86888E</exif:GPSLongitude>\n" +
			" </rdf:Description>\n\n <rdf:Description rdf:about=''\n" +
			"  xmlns:photoshop='http://ns.adobe.com/photoshop/1.0/'>\n" +
			"  <photoshop:City>Valbone</photoshop:City>\n" +
			"  <photoshop:Country>Shqipëri</photoshop:Country>\n" +
			"  <photoshop:DateCreated>2023-06-29T11:21:36</photoshop:DateCreated>\n" +
			"  <photoshop:State>Kukes County</photoshop:State>\n </rdf:Description>" +
			"\n\n</rdf:RDF>\n</x:xmpmeta>\n";

		var xmpMeta = XmpMetaFactory.ParseFromString(xmpData);

		var container = new List<Directory>();
		var dir2 = new XmpDirectory();
		dir2.SetXmpMeta(xmpMeta);
		container.Add(dir2);

		const string propertyPath = "exif:GPSLatitude";

		// Act
		var result = ReadMetaExif.GetXmpGeoData(container, propertyPath);

		// Assert
		Assert.AreEqual(42.461675, result, 0.0000000001);
	}

	[TestMethod]
	public void TestGetXmpGeoData2()
	{
		// Arrange

		const string xmpData =
			"<x:xmpmeta xmlns:x='adobe:ns:meta/' x:xmptk='Image::ExifTool 12.56'>\n" +
			"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>\n\n " +
			"<rdf:Description rdf:about=''\n  xmlns:Iptc4xmpCore='http://iptc.org/std/Iptc4xmpCore/1.0/xmlns/'>\n" +
			"  <Iptc4xmpCore:CountryCode>ALB</Iptc4xmpCore:CountryCode>\n </rdf:Description>\n\n" +
			" <rdf:Description rdf:about=''\n  xmlns:exif='http://ns.adobe.com/exif/1.0/'>\n" +
			"  <exif:GPSAltitude>800796/527</exif:GPSAltitude>\n" +
			"  <exif:GPSAltitudeRef>0</exif:GPSAltitudeRef>\n" +
			"  <exif:GPSLatitude>42,27.7005N</exif:GPSLatitude>\n" +
			"  <exif:GPSLongitude>19,52.86888E</exif:GPSLongitude>\n" +
			" </rdf:Description>\n\n <rdf:Description rdf:about=''\n" +
			"  xmlns:photoshop='http://ns.adobe.com/photoshop/1.0/'>\n" +
			"  <photoshop:City>Valbone</photoshop:City>\n" +
			"  <photoshop:Country>Shqipëri</photoshop:Country>\n" +
			"  <photoshop:DateCreated>2023-06-29T11:21:36</photoshop:DateCreated>\n" +
			"  <photoshop:State>Kukes County</photoshop:State>\n </rdf:Description>" +
			"\n\n</rdf:RDF>\n</x:xmpmeta>\n";

		var xmpMeta = XmpMetaFactory.ParseFromString(xmpData);

		var container = new List<Directory>();
		var dir2 = new XmpDirectory();
		dir2.SetXmpMeta(xmpMeta);
		container.Add(dir2);

		const string propertyPath = "exif:GPSLongitude";

		// Act
		var result = ReadMetaExif.GetXmpGeoData(container, propertyPath);

		// Assert
		Assert.AreEqual(19.881148, result, 0.0000000001);
	}

	[TestMethod]
	public void ExifRead_QdrawImageStabilization_On()
	{
		const string xmpData = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " +
							   "xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description " +
							   "rdf:about='' xmlns:qdraw='https://qdraw.nl/ns/qdraw/1.0/'>" +
							   "<qdraw:ImageStabilization>On</qdraw:ImageStabilization>" +
							   "</rdf:Description></rdf:RDF></x:xmpmeta>";

		var xmpMeta = XmpMetaFactory.ParseFromString(xmpData);
		var container = new List<Directory>();
		var dir = new XmpDirectory();
		dir.SetXmpMeta(xmpMeta);
		container.Add(dir);

		var item = new FileIndexItem();
		ReadMetaExif.SetArrayBasedItemsAiClassificationTest(container, item);

		Assert.AreEqual(ImageStabilisationType.On, item.ImageStabilisation);
	}

	[TestMethod]
	public void ExifRead_QdrawImageStabilization_Off()
	{
		const string xmpData = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " +
							   "xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description " +
							   "rdf:about='' xmlns:qdraw='https://qdraw.nl/ns/qdraw/1.0/'>" +
							   "<qdraw:ImageStabilization>Off</qdraw:ImageStabilization>" +
							   "</rdf:Description></rdf:RDF></x:xmpmeta>";

		var xmpMeta = XmpMetaFactory.ParseFromString(xmpData);
		var container = new List<Directory>();
		var dir = new XmpDirectory();
		dir.SetXmpMeta(xmpMeta);
		container.Add(dir);

		var item = new FileIndexItem();
		ReadMetaExif.SetArrayBasedItemsAiClassificationTest(container, item);

		Assert.AreEqual(ImageStabilisationType.Off, item.ImageStabilisation);
	}
}
