using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.video.Process;
using starsky.foundation.video.Process.Interfaces;
using starsky.foundation.video.Process.Types;
using starskytest.FakeCreateAn;

namespace starskytest.FakeMocks;

public class FakeIVideoProcess(ISelectorStorage selectorStorage) : IVideoProcess
{
	private readonly IStorage _temporaryStorage =
		selectorStorage.Get(SelectorStorage.StorageServices.Temporary);

	private readonly IStorage _thumbnailStorage =
		selectorStorage.Get(SelectorStorage.StorageServices.Thumbnail);

	private VideoResult _result = new(true, string.Empty,
		SelectorStorage.StorageServices.Thumbnail, "Mocked");

	/// <summary>
	///     Image that the fake ffmpeg returns, a tiny jpeg when not set
	/// </summary>
	public byte[]? Frame { get; set; }

	/// <summary>
	///     Report the frame without a storage type
	/// </summary>
	public bool OmitResultPathType { get; set; }

	/// <summary>
	///     Report success without a frame
	/// </summary>
	public bool OmitResultPath { get; set; }

	/// <summary>
	///     Every type that was requested, in order
	/// </summary>
	public List<VideoProcessTypes> RequestedTypes { get; } = [];

	/// <summary>
	///     These types fail, all others use the configured result
	/// </summary>
	public HashSet<VideoProcessTypes> FailingTypes { get; } = [];

	public async Task<VideoResult> RunVideo(string subPath, string? beforeFileHash,
		VideoProcessTypes type)
	{
		ArgumentNullException.ThrowIfNull(beforeFileHash);
		RequestedTypes.Add(type);
		if ( FailingTypes.Contains(type) )
		{
			return new VideoResult { IsSuccess = false, ErrorMessage = $"{type} Mocked" };
		}

		var thumbnailName = ThumbnailNameHelper.Combine(beforeFileHash, ThumbnailSize.ExtraLarge,
			ThumbnailImageFormat.jpg);

		await _thumbnailStorage.WriteStreamAsync(new MemoryStream(Frame ?? [.. CreateAnImage.Bytes]),
			thumbnailName
		);

		_result.ResultPath = OmitResultPath ? null : thumbnailName;
		_result.ResultPathType =
			OmitResultPathType ? null : SelectorStorage.StorageServices.Thumbnail;
		return _result;
	}

	/// <summary>
	///     Every tile grid that was requested
	/// </summary>
	public List<ImageTileGrid> RequestedTileGrids { get; } = [];

	public Task<VideoResult> RunTileGrid(string subPath, string beforeFileHash,
		ImageTileGrid grid)
	{
		RequestedTileGrids.Add(grid);
		return RunVideo(subPath, beforeFileHash, VideoProcessTypes.Thumbnail);
	}

	public bool CleanTemporaryFile(string resultResultPath,
		SelectorStorage.StorageServices? resultResultPathType)
	{
		return _temporaryStorage.ExistFile(resultResultPath) &&
			   _temporaryStorage.FileDelete(resultResultPath);
	}

	public void SetSuccessResult()
	{
		_result = new VideoResult(true, string.Empty,
			SelectorStorage.StorageServices.Thumbnail,
			"Mocked");
	}

	public void SetFailureResult(string errorMessage)
	{
		_result = new VideoResult { IsSuccess = false, ErrorMessage = $"{errorMessage} Mocked" };
	}
}
