using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

[TestClass]
public class GpxThumbnailGeneratorTests
{
	private const string SubPath = "/test.gpx";
	private const string FileHash = "GPXHASH";

	private static string SegmentXml(int points, double lat)
	{
		var sb = new StringBuilder("<trkseg>");
		for ( var i = 0; i < points; i++ )
		{
			sb.Append(System.FormattableString.Invariant(
				$"<trkpt lat=\"{lat + i * 0.0001}\" lon=\"{5 + i * 0.0002}\"><ele>1</ele></trkpt>"));
		}

		return sb.Append("</trkseg>").ToString();
	}

	private static (GpxThumbnailGenerator, FakeIStorage) Create(params int[] segmentPointCounts)
	{
		return Create(null, null, segmentPointCounts);
	}

	private static (GpxThumbnailGenerator, FakeIStorage) Create(
		FakeIOpenStreetMapTileClient? tileClient, AppSettings? appSettings,
		params int[] segmentPointCounts)
	{
		var xml = "<?xml version=\"1.0\"?><gpx xmlns=\"http://www.topografix.com/GPX/1/1\"><trk>" +
				  string.Concat(segmentPointCounts.Select((c, i) => SegmentXml(c, 52 + i * 0.01))) +
				  "</trk></gpx>";
		var storage = new FakeIStorage([], [SubPath], [Encoding.UTF8.GetBytes(xml)]);
		return (new GpxThumbnailGenerator(new FakeSelectorStorage(storage),
			new FakeIWebLogger(), tileClient, appSettings), storage);
	}

	[TestMethod]
	public async Task GenerateThumbnail_MultipleSegments_WritesThumbnails()
	{
		var (generator, storage) = Create(30, 25);

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg,
			[ThumbnailSize.ExtraLarge, ThumbnailSize.Small]) ).ToList();

		Assert.IsTrue(result.All(p => p.Success), string.Join(",", result.Select(p => p.ErrorMessage)));
		Assert.IsTrue(storage.ExistFile(
			ThumbnailNameHelper.Combine(FileHash, ThumbnailSize.ExtraLarge,
				ThumbnailImageFormat.jpg)));
		Assert.IsTrue(storage.ExistFile(
			ThumbnailNameHelper.Combine(FileHash, ThumbnailSize.Small,
				ThumbnailImageFormat.jpg)));
	}

	[TestMethod]
	public async Task GenerateThumbnail_SmallSegmentIgnored_OthersStillDrawn()
	{
		var (generator, _) = Create(3, 30);

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.IsTrue(result.All(p => p.Success));
	}

	[TestMethod]
	public async Task GenerateThumbnail_NotEnoughPoints_NoThumbnailAndNoErrorLog()
	{
		var (generator, storage) = Create(3, 5);

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.DoesNotContain(p => p.Success, result);
		Assert.Contains(p =>
			p.ErrorMessage == GpxThumbnailGenerator.NotEnoughPointsMessage && !p.ErrorLog, result);
		Assert.IsFalse(storage.ExistFile(
			ThumbnailNameHelper.Combine(FileHash, ThumbnailSize.ExtraLarge,
				ThumbnailImageFormat.jpg)));
	}

	[TestMethod]
	public async Task GenerateThumbnail_InvalidXml_Fails()
	{
		var storage = new FakeIStorage([], [SubPath], [Encoding.UTF8.GetBytes("<gpx")]);
		var generator = new GpxThumbnailGenerator(new FakeSelectorStorage(storage),
			new FakeIWebLogger());

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.DoesNotContain(p => p.Success, result);
	}

	[TestMethod]
	public async Task GenerateThumbnail_NotGpxExtension_NotSupported()
	{
		var storage = new FakeIStorage([], ["/a.txt"], [new byte[] { 1 }]);
		var generator = new GpxThumbnailGenerator(new FakeSelectorStorage(storage),
			new FakeIWebLogger());

		var result = ( await generator.GenerateThumbnail("/a.txt", FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.DoesNotContain(p => p.Success, result);
	}

	[TestMethod]
	public async Task GenerateThumbnail_Online_RequestsMapTiles()
	{
		var tileClient = new FakeIOpenStreetMapTileClient();
		var (generator, _) = Create(tileClient, new AppSettings(), 30);

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.IsTrue(result.All(p => p.Success));
		Assert.AreEqual(1, tileClient.CallCount);
		Assert.IsNotEmpty(tileClient.LastRequest);
	}

	[TestMethod]
	public async Task GenerateThumbnail_Offline_FallsBackToWhiteBackground()
	{
		var tileClient = new FakeIOpenStreetMapTileClient(false);
		var (generator, storage) = Create(tileClient, new AppSettings(), 30);

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.IsTrue(result.All(p => p.Success));
		Assert.AreEqual(1, tileClient.CallCount);
		Assert.IsTrue(storage.ExistFile(ThumbnailNameHelper.Combine(FileHash,
			ThumbnailSize.ExtraLarge, ThumbnailImageFormat.jpg)));
	}

	[TestMethod]
	public async Task GenerateThumbnail_SettingOff_NeverRequestsTiles()
	{
		var tileClient = new FakeIOpenStreetMapTileClient();
		var (generator, _) = Create(tileClient,
			new AppSettings { GpxThumbnailOpenStreetMap = false }, 30);

		await generator.GenerateThumbnail(SubPath, FileHash, ThumbnailImageFormat.jpg,
			[ThumbnailSize.ExtraLarge]);

		Assert.AreEqual(0, tileClient.CallCount);
	}

	private sealed class ThrowingStorage(byte[] content, bool throwOnRead, bool throwOnWrite)
		: FakeIStorage([], [SubPath], [content])
	{
		public override Stream ReadStream(string path, int maxRead = -1)
		{
			return throwOnRead ? throw new IOException("read failed") : base.ReadStream(path, maxRead);
		}

		public override Task<bool> WriteStreamAsync(Stream stream, string path)
		{
			return throwOnWrite ? throw new IOException("write failed") : base.WriteStreamAsync(stream, path);
		}
	}

	[TestMethod]
	public async Task GenerateThumbnail_ReadFails_ReturnsFailure()
	{
		var storage = new ThrowingStorage([1], true, false);
		var generator = new GpxThumbnailGenerator(new FakeSelectorStorage(storage),
			new FakeIWebLogger());

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.DoesNotContain(p => p.Success, result);
		Assert.Contains(p => p.ErrorMessage == "read failed", result);
	}

	[TestMethod]
	public async Task GenerateThumbnail_WriteFails_ReturnsFailure()
	{
		var xml = "<?xml version=\"1.0\"?><gpx xmlns=\"http://www.topografix.com/GPX/1/1\"><trk>" +
				  SegmentXml(30, 52) + "</trk></gpx>";
		var storage = new ThrowingStorage(Encoding.UTF8.GetBytes(xml), false, true);
		var generator = new GpxThumbnailGenerator(new FakeSelectorStorage(storage),
			new FakeIWebLogger());

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.DoesNotContain(p => p.Success, result);
		Assert.Contains(p => p.ErrorMessage == "write failed", result);
	}

	[TestMethod]
	public async Task GenerateThumbnail_NoTileClient_WhiteBackground()
	{
		var (generator, _) = Create(null, new AppSettings(), 30);

		var result = ( await generator.GenerateThumbnail(SubPath, FileHash,
			ThumbnailImageFormat.jpg, [ThumbnailSize.ExtraLarge]) ).ToList();

		Assert.IsTrue(result.All(p => p.Success));
	}

	[TestMethod]
	public async Task GenerateThumbnail_TileClientWithoutAppSettings_RequestsTiles()
	{
		var tileClient = new FakeIOpenStreetMapTileClient();
		var (generator, _) = Create(tileClient, null, 30);

		await generator.GenerateThumbnail(SubPath, FileHash, ThumbnailImageFormat.jpg,
			[ThumbnailSize.ExtraLarge]);

		Assert.AreEqual(1, tileClient.CallCount);
	}
}
