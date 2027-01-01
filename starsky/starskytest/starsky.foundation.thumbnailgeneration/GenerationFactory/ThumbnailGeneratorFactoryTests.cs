using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.video.Process.Types;
using starskytest.FakeCreateAn.CreateAnImageAvif;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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
		var videoProcess = new FakeIVideoProcess(storage);
		var generator = new FfmpegVideoThumbnailGenerator(storage, videoProcess,
			new FakeIWebLogger(), ExtensionRolesHelper.IsExtensionImageAvif);

		var results = ( await generator.GenerateThumbnail("/test.avif", "avifHash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Large]) ).ToList();

		Assert.IsTrue(results.TrueForAll(p => p.Success));
		CollectionAssert.AreEqual(new List<VideoProcessTypes> { VideoProcessTypes.Thumbnail },
			videoProcess.RequestedTypes);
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
