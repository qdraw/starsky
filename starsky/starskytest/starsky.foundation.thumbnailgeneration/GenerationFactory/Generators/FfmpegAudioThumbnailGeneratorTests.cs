using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.thumbnailgeneration.GenerationFactory;
using starsky.foundation.thumbnailgeneration.GenerationFactory.EmbeddedRawThumbnail;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starsky.foundation.video.Process.Types;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

[TestClass]
public class FfmpegAudioThumbnailGeneratorTests
{
	private static (FfmpegAudioThumbnailGenerator, FakeIVideoProcess) Create(string subPath,
		VideoProcessTypes type)
	{
		var selectorStorage = new FakeSelectorStorage(new FakeIStorage([], [subPath]));
		var videoProcess = new FakeIVideoProcess(selectorStorage);
		return (new FfmpegAudioThumbnailGenerator(selectorStorage, videoProcess,
			new FakeIWebLogger(), type), videoProcess);
	}

	[TestMethod]
	[DataRow("/test.m4a", VideoProcessTypes.AudioCoverArt)]
	[DataRow("/test.mp3", VideoProcessTypes.AudioWaveform)]
	public async Task GenerateThumbnail_PassesProcessTypeToFfmpeg(string subPath,
		VideoProcessTypes type)
	{
		var (generator, videoProcess) = Create(subPath, type);
		videoProcess.SetSuccessResult();

		var result = ( await generator.GenerateThumbnail(subPath, "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]) ).ToList();

		Assert.IsNotEmpty(result);
		Assert.HasCount(1, videoProcess.RequestedTypes);
		Assert.AreEqual(type, videoProcess.RequestedTypes[0]);
	}

	[TestMethod]
	public async Task GenerateThumbnail_ProcessFails_ReturnsFailedResult()
	{
		var (generator, videoProcess) =
			Create("/test.m4a", VideoProcessTypes.AudioCoverArt);
		videoProcess.SetFailureResult("Error");

		var result = ( await generator.GenerateThumbnail("/test.m4a", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]) ).ToList();

		Assert.IsNotEmpty(result);
		Assert.IsFalse(result.All(r => r.Success));
	}

	[TestMethod]
	public async Task GenerateThumbnail_NotAnAudioFile_IsNotFound()
	{
		var (generator, videoProcess) = Create("/test.mp4", VideoProcessTypes.AudioCoverArt);

		var result = ( await generator.GenerateThumbnail("/test.mp4", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]) ).ToList();

		Assert.IsEmpty(videoProcess.RequestedTypes);
		Assert.IsFalse(result.All(r => r.Success));
	}

	[TestMethod]
	public async Task GenerateThumbnail_CoverArtMissing_IsNotLoggedAsError()
	{
		var selectorStorage = new FakeSelectorStorage(new FakeIStorage([], ["/test.m4a"]));
		var videoProcess = new FakeIVideoProcess(selectorStorage);
		videoProcess.SetFailureResult("no cover");
		var logger = new FakeIWebLogger();
		var generator = new FfmpegAudioThumbnailGenerator(selectorStorage, videoProcess, logger,
			VideoProcessTypes.AudioCoverArt);

		var result = ( await generator.GenerateThumbnail("/test.m4a", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]) ).ToList();

		Assert.DoesNotContain(r => r.Success, result);
		Assert.DoesNotContain(r => r.ErrorLog, result);
		Assert.IsEmpty(logger.TrackedExceptions);
	}

	[TestMethod]
	public async Task GenerateThumbnail_WaveformFails_IsLoggedAsError()
	{
		var selectorStorage = new FakeSelectorStorage(new FakeIStorage([], ["/test.m4a"]));
		var videoProcess = new FakeIVideoProcess(selectorStorage);
		videoProcess.SetFailureResult("no waveform");
		var logger = new FakeIWebLogger();
		var generator = new FfmpegAudioThumbnailGenerator(selectorStorage, videoProcess, logger,
			VideoProcessTypes.AudioWaveform);

		var result = ( await generator.GenerateThumbnail("/test.m4a", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]) ).ToList();

		Assert.Contains(r => r.ErrorLog, result);
		Assert.IsNotEmpty(logger.TrackedExceptions);
	}

	[TestMethod]
	public async Task Factory_CoverArtMissing_FallsBackToWaveform()
	{
		var selectorStorage = new FakeSelectorStorage(new FakeIStorage([], ["/test.mp3"]));
		var videoProcess = new FakeIVideoProcess(selectorStorage);
		videoProcess.FailingTypes.Add(VideoProcessTypes.AudioCoverArt);
		var logger = new FakeIWebLogger();
		var factory = new ThumbnailGeneratorFactory(selectorStorage, logger, videoProcess,
			new FakeINativePreviewThumbnailGenerator(),
			new EmbeddedRawThumbnailGenerator(selectorStorage,
				new FakeEmbeddedRawThumbnailService(selectorStorage), logger, new AppSettings()));

		var result = ( await factory.GetGenerator("/test.mp3").GenerateThumbnail("/test.mp3",
			"hash", ThumbnailImageFormat.jpg, [ThumbnailSize.Small]) ).ToList();

		Assert.AreSequenceEqual(
			[VideoProcessTypes.AudioCoverArt, VideoProcessTypes.AudioWaveform],
			videoProcess.RequestedTypes);
		Assert.Contains(r => r.Success, result);
	}
}
