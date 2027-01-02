using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.video.Process.Types;
using starskytest.FakeCreateAn.CreateAnImageAvif;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SkiaSharp;
using starsky.foundation.thumbnailgeneration.GenerationFactory;
using starsky.foundation.thumbnailgeneration.GenerationFactory.EmbeddedRawThumbnail;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;
using starskytest.starsky.foundation.rawdecode;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory;

[TestClass]
public class ThumbnailGeneratorFactoryTests
{
	public TestContext TestContext { get; set; } = null!;

	private readonly ThumbnailGeneratorFactory _factory;

	public ThumbnailGeneratorFactoryTests()
	{
		var selectorStorageMock = new FakeSelectorStorage();
		var loggerMock = new FakeIWebLogger();
		var videoProcessMock = new FakeIVideoProcess(selectorStorageMock);
		_factory = new ThumbnailGeneratorFactory(selectorStorageMock, loggerMock, videoProcessMock,
			new FakeINativePreviewThumbnailGenerator(),
			new EmbeddedRawThumbnailGenerator(selectorStorageMock,
				new FakeEmbeddedRawThumbnailService(selectorStorageMock), loggerMock, new AppSettings()));
	}

	[TestMethod]
	[Timeout(5000, CooperativeCancellation = true)]
	[DataRow("test.jpg", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.mp4", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.m4a", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.mp3", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.aac", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.wav", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.txt", typeof(NotSupportedFallbackThumbnailGenerator))]
	[DataRow("test.arw", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.gif", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.heic", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.avif", typeof(CompositeThumbnailGenerator))]
	[DataRow("test.gpx", typeof(CompositeThumbnailGenerator))]
	public void GetGenerator_ReturnsCorrectGenerator(string filePath, Type expectedType)
	{
		// Act
		var generator = _factory.GetGenerator(filePath);

		// Assert
		Assert.IsInstanceOfType(generator, expectedType);
	}

	[TestMethod]
	public void GetGenerator_RawDecodeSetting_ReturnsComposite()
	{
		var storage = new FakeSelectorStorage();
		var logger = new FakeIWebLogger();
		var factory = new ThumbnailGeneratorFactory(storage, logger,
			new FakeIVideoProcess(storage), new FakeINativePreviewThumbnailGenerator(),
			new EmbeddedRawThumbnailGenerator(storage,
				new FakeEmbeddedRawThumbnailService(storage), logger, new AppSettings()),
			new AppSettings { RawDecodeThumbnail = true });

		Assert.IsInstanceOfType<CompositeThumbnailGenerator>(factory.GetGenerator("test.raf"));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void GetGenerator_Heic_ReturnsComposite(bool heifDecode)
	{
		var storage = new FakeSelectorStorage();
		var logger = new FakeIWebLogger();
		var factory = new ThumbnailGeneratorFactory(storage, logger,
			new FakeIVideoProcess(storage), new FakeINativePreviewThumbnailGenerator(),
			new EmbeddedRawThumbnailGenerator(storage,
				new FakeEmbeddedRawThumbnailService(storage), logger, new AppSettings()),
			new AppSettings { HeifDecodeThumbnail = heifDecode });

		Assert.IsInstanceOfType<CompositeThumbnailGenerator>(factory.GetGenerator("test.heic"));
	}

	[TestMethod]
	public async Task FfmpegThumbnailGenerator_Avif_GeneratesThumbnail()
	{
		var storage = new FakeSelectorStorage(new FakeIStorage(["/"], ["/test.avif"],
			new List<byte[]> { new CreateAnImageAvif().Bytes.ToArray() }));
		// half as wide as the 64 x 48 image, as with the first tile of a grid
		using var tile = new SKBitmap(32, 48);
		using var tileJpeg = tile.Encode(SKEncodedImageFormat.Jpeg, 90);
		var videoProcess = new FakeIVideoProcess(storage) { Frame = tileJpeg.ToArray() };
		var generator = new FfmpegAvifThumbnailGenerator(storage, videoProcess,
			new FakeIWebLogger(), new AppSettings());

		var results = ( await generator.GenerateThumbnail("/test.avif", "avifHash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Large]) ).ToList();

		Assert.IsTrue(results.TrueForAll(p => p.Success));
		Assert.AreEqual(new ImageTileGrid(2, 1, 64, 48),
			videoProcess.RequestedTileGrids.Single());
	}

	[TestMethod]
	public async Task FfmpegThumbnailGenerator_Avif_FrameWithoutStorageType()
	{
		var storage = new FakeSelectorStorage(new FakeIStorage(["/"], ["/test.avif"],
			new List<byte[]> { new CreateAnImageAvif().Bytes.ToArray() }));
		using var tile = new SKBitmap(32, 48);
		using var tileJpeg = tile.Encode(SKEncodedImageFormat.Jpeg, 90);
		var videoProcess = new FakeIVideoProcess(storage)
		{
			Frame = tileJpeg.ToArray(), OmitResultPathType = true
		};
		var generator = new FfmpegAvifThumbnailGenerator(storage, videoProcess,
			new FakeIWebLogger(), new AppSettings());

		await generator.GenerateThumbnail("/test.avif", "avifHash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Large]);

		Assert.AreEqual(new ImageTileGrid(2, 1, 64, 48),
			videoProcess.RequestedTileGrids.Single());
	}

	[TestMethod]
	public async Task FfmpegThumbnailGenerator_Avif_UnreadableFrame_NoTileGrid()
	{
		var storage = new FakeSelectorStorage(new FakeIStorage(["/"], ["/test.avif"],
			new List<byte[]> { new CreateAnImageAvif().Bytes.ToArray() }));
		var videoProcess = new FakeIVideoProcess(storage) { Frame = [1, 2, 3] };
		var generator = new FfmpegAvifThumbnailGenerator(storage, videoProcess,
			new FakeIWebLogger(), new AppSettings());

		var results = ( await generator.GenerateThumbnail("/test.avif", "avifHash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Large]) ).ToList();

		Assert.IsTrue(results.TrueForAll(p => !p.Success));
		Assert.IsEmpty(videoProcess.RequestedTileGrids);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task FfmpegThumbnailGenerator_Avif_NoFrame_Fails(bool succeedWithoutPath)
	{
		var storage = new FakeSelectorStorage(new FakeIStorage(["/"], ["/test.avif"],
			new List<byte[]> { new CreateAnImageAvif().Bytes.ToArray() }));
		var videoProcess = new FakeIVideoProcess(storage) { OmitResultPath = succeedWithoutPath };
		if ( !succeedWithoutPath )
		{
			videoProcess.FailingTypes.Add(VideoProcessTypes.Thumbnail);
		}

		var generator = new FfmpegAvifThumbnailGenerator(storage, videoProcess,
			new FakeIWebLogger(), new AppSettings());

		var results = ( await generator.GenerateThumbnail("/test.avif", "avifHash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Large]) ).ToList();

		Assert.IsTrue(results.TrueForAll(p => !p.Success));
		Assert.IsEmpty(videoProcess.RequestedTileGrids);
	}

	[TestMethod]
	[DataRow(6000, 4000, 1024, 576, 6, 7)]
	[DataRow(2048, 1024, 1024, 1024, 2, 1)]
	public void ImageTileGrid_FromTileSize(int width, int height, int tileWidth,
		int tileHeight, int columns, int rows)
	{
		var grid = ImageTileGrid.FromTileSize(width, height, tileWidth, tileHeight);

		Assert.AreEqual(new ImageTileGrid(columns, rows, width, height), grid);
	}

	[TestMethod]
	[DataRow(640, 480, 640, 480)] // not tiled
	[DataRow(640, 480, 480, 640)] // rotated
	[DataRow(0, 0, 640, 480)] // unknown size
	[DataRow(60000, 60000, 64, 64)] // too many tiles
	public void ImageTileGrid_FromTileSize_NotNeeded(int width, int height, int tileWidth,
		int tileHeight)
	{
		Assert.IsNull(ImageTileGrid.FromTileSize(width, height, tileWidth, tileHeight));
	}

	[TestMethod]
	public void ImageTileGrid_ToFfmpegArguments()
	{
		var arguments = new ImageTileGrid(2, 1, 100, 50).ToFfmpegArguments();

		Assert.AreEqual("-filter_complex \"[0:v:0][0:v:1]xstack=inputs=2:grid=2x1," +
						"crop=100:50:0:0[out]\" -map \"[out]\" -frames:v 1", arguments);
	}

	[TestMethod]
	public void RawDecodeThumbnailGenerator_RenderJpeg_ProducesJpeg()
	{
		var samples = new ushort[8 * 4];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( 2000 + ( i * 300 ) );
		}

		var file = SyntheticRaf.Create(8, 4, 14, SyntheticRaf.Words(samples), "X70");
		var jpeg = RawDecodeThumbnailGenerator.RenderJpeg(file, TestContext.CancellationToken);

		Assert.AreEqual(0xFF, jpeg[0]);
		Assert.AreEqual(0xD8, jpeg[1]);
	}
}
