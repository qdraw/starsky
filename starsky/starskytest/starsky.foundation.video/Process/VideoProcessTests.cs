using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Services;
using starsky.foundation.storage.Storage;
using starsky.foundation.video.GetDependencies.Models;
using starsky.foundation.video.Process;
using starsky.foundation.video.Process.Types;
using starskytest.FakeCreateAn.CreateAnQuickTimeMp4;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.video.Process;

[TestClass]
public class VideoProcessTests
{
	private readonly FakeIFfMpegDownload _ffMpegDownload;
	private readonly FakeIStorage _storage;
	private readonly VideoProcess _videoProcess;

	public VideoProcessTests()
	{
		var logger = new FakeIWebLogger();
		_storage = new FakeIStorage(["/"],
			["/test.mp4"],
			new List<byte[]?> { CreateAnQuickTimeMp4.Bytes.ToArray() });
		_ffMpegDownload = new FakeIFfMpegDownload();
		var thumbnailPost = new VideoProcessThumbnailPost(new FakeSelectorStorage(_storage));

		var selectorStorage = new FakeSelectorStorage();
		selectorStorage.SetStorage(_storage);

		_videoProcess = new VideoProcess(selectorStorage, _ffMpegDownload,
			thumbnailPost, logger,
			new FullFilePathExistsService(selectorStorage, new AppSettings()));
	}

	[TestCleanup]
	public void CleanUpVideoProcessTests()
	{
		FakeIFfMpegDownload.CleanUp();
	}

	[TestMethod]
	public async Task RunVideo_Default_False()
	{
		var result = await _videoProcess.RunVideo("/test",
			"beforeFileHash",
			VideoProcessTypesTests.InvalidEnum());
		Assert.IsFalse(result.IsSuccess);
	}

	[TestMethod]
	public async Task RunVideo_Thumbnail_Success()
	{
		// Arrange
		const string subPath = "/test.mp4";
		var fileHashService = new FileHash(_storage, new FakeIWebLogger());
		var beforeFileHash = ( await fileHashService.GetHashCodeAsync(subPath,
			ExtensionRolesHelper.ImageFormat.mp4) ).Key;
		var expectedPath = $"{beforeFileHash}.jpg";

		const VideoProcessTypes type = VideoProcessTypes.Thumbnail;

		_ffMpegDownload.SetDownloadStatus(FfmpegDownloadStatus.Ok);
		await _ffMpegDownload.DownloadFfMpeg();

		// Act
		var result = await _videoProcess.RunVideo(subPath, beforeFileHash, type);

		// Assert
		Assert.IsTrue(result.IsSuccess);
		Assert.AreEqual(SelectorStorage.StorageServices.Temporary, result.ResultPathType);
		Assert.AreEqual(expectedPath, result.ResultPath);
	}

	[TestMethod]
	public async Task RunTileGrid_Success()
	{
		_ffMpegDownload.SetDownloadStatus(FfmpegDownloadStatus.Ok);
		await _ffMpegDownload.DownloadFfMpeg();

		var result = await _videoProcess.RunTileGrid("/test.mp4", "hash",
			new ImageTileGrid(2, 1, 64, 48));

		Assert.IsTrue(result.IsSuccess);
		Assert.AreEqual(SelectorStorage.StorageServices.Temporary, result.ResultPathType);
		Assert.AreEqual("hash.jpg", result.ResultPath);
	}

	[TestMethod]
	[DataRow(VideoProcessTypes.AudioCoverArt)]
	[DataRow(VideoProcessTypes.AudioWaveform)]
	public async Task RunVideo_Audio_Success(VideoProcessTypes type)
	{
		const string subPath = "/test.mp4";
		var fileHashService = new FileHash(_storage, new FakeIWebLogger());
		var beforeFileHash = ( await fileHashService.GetHashCodeAsync(subPath,
			ExtensionRolesHelper.ImageFormat.mp4) ).Key;

		_ffMpegDownload.SetDownloadStatus(FfmpegDownloadStatus.Ok);
		await _ffMpegDownload.DownloadFfMpeg();

		var result = await _videoProcess.RunVideo(subPath, beforeFileHash, type);

		Assert.IsTrue(result.IsSuccess);
		Assert.AreEqual(SelectorStorage.StorageServices.Temporary, result.ResultPathType);
		Assert.AreEqual($"{beforeFileHash}.jpg", result.ResultPath);
	}

	[TestMethod]
	[DataRow(VideoProcessTypes.AudioCoverArt)]
	[DataRow(VideoProcessTypes.AudioWaveform)]
	public async Task RunVideo_Audio_FfmpegDownloadFailed(VideoProcessTypes type)
	{
		_ffMpegDownload.SetDownloadStatus(FfmpegDownloadStatus.DownloadBinariesFailed);

		var result = await _videoProcess.RunVideo("test.m4a", "hash", type);

		Assert.IsFalse(result.IsSuccess);
		Assert.AreEqual("FFMpeg download failed", result.ErrorMessage);
	}

	[TestMethod]
	public async Task RunVideo_Thumbnail_FfmpegDownloadFailed()
	{
		// Arrange
		_ffMpegDownload.SetDownloadStatus(FfmpegDownloadStatus.DownloadBinariesFailed);
		const string subPath = "test.mp4";
		const string beforeFileHash = "hash";
		const VideoProcessTypes type = VideoProcessTypes.Thumbnail;

		// Act
		var result = await _videoProcess.RunVideo(subPath, beforeFileHash, type);

		// Assert
		Assert.IsFalse(result.IsSuccess);
		Assert.AreEqual("FFMpeg download failed", result.ErrorMessage);
	}

	[TestMethod]
	[DataRow(VideoProcessTypes.AudioCoverArt, false)]
	[DataRow(VideoProcessTypes.AudioWaveform, true)]
	[DataRow(VideoProcessTypes.Thumbnail, true)]
	public async Task RunVideo_FfmpegFails_LogLevelDependsOnType(VideoProcessTypes type,
		bool expectError)
	{
		if ( new AppSettings().IsWindows )
		{
			Assert.Inconclusive("This test is only applicable on Unix-based systems.");
			return;
		}

		var logger = new FakeIWebLogger();
		var selectorStorage = new FakeSelectorStorage(_storage);
		_ffMpegDownload.StubScript = "#!/bin/bash\nexit 1";
		var sut = new VideoProcess(selectorStorage, _ffMpegDownload,
			new VideoProcessThumbnailPost(selectorStorage), logger,
			new FullFilePathExistsService(selectorStorage, new AppSettings()));

		var result = await sut.RunVideo("/test.mp4", "hash", type);

		Assert.IsFalse(result.IsSuccess);
		Assert.AreEqual("Generation failed", result.ErrorMessage);
		Assert.AreEqual(!expectError,
			logger.TrackedDebug.Any(p => p.Item2?.Contains("no embedded image") == true));
		Assert.AreEqual(expectError,
			logger.TrackedExceptions.Any(p =>
				p.Item2?.Contains("Thumbnail generation Failed") == true));
	}

	[TestMethod]
	[DataRow("test.mp4", SelectorStorage.StorageServices.Temporary, true)]
	[DataRow("not-found", SelectorStorage.StorageServices.Temporary, false)]
	[DataRow("not-found", SelectorStorage.StorageServices.Thumbnail, false)]
	[DataRow("test.mp4", SelectorStorage.StorageServices.Thumbnail, false)]
	public async Task CleanTemporaryFileTest(string subPath,
		SelectorStorage.StorageServices? resultResultPathType, bool expected)
	{
		// Arrange
		await _storage.WriteStreamAsync(
			new MemoryStream([.. CreateAnQuickTimeMp4.Bytes]),
			"test.mp4");

		// Act
		var result = _videoProcess.CleanTemporaryFile(subPath,
			resultResultPathType);

		// Assert
		Assert.AreEqual(expected, result);
	}
}
