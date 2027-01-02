using System.Collections.Generic;
using System.Threading.Tasks;
using SkiaSharp;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.readmeta.ReadMetaHelpers;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Shared;
using starsky.foundation.thumbnailgeneration.Models;
using starsky.foundation.video.Process;
using starsky.foundation.video.Process.Interfaces;
using starsky.foundation.video.Process.Types;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

/// <summary>
///     AVIF thumbnails decoded by ffmpeg, for systems without an operating system decoder
///     and for the variants that decoder cannot read (macOS: 4:2:2)
/// </summary>
public class FfmpegAvifThumbnailGenerator(
	ISelectorStorage selectorStorage,
	IVideoProcess videoProcess,
	IWebLogger logger,
	AppSettings appSettings)
	: IThumbnailGenerator
{
	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat,
		List<ThumbnailSize> thumbnailSizes)
	{
		return await new SharedGenerate(selectorStorage, logger).GenerateThumbnail(
			ResizeThumbnailFromSourceImage, ExtensionRolesHelper.IsExtensionImageAvif,
			singleSubPath, fileHash, imageFormat, thumbnailSizes);
	}

	private async Task<GenerationResultModel> ResizeThumbnailFromSourceImage(
		ThumbnailSize biggestThumbnailSize, string singleSubPath, string fileHash,
		ThumbnailImageFormat imageFormat)
	{
		var result = await videoProcess.RunVideo(singleSubPath, fileHash,
			VideoProcessTypes.Thumbnail);

		if ( result is { IsSuccess: true, ResultPath: not null } )
		{
			var grid = GetMissingTileGrid(singleSubPath, result);
			if ( grid != null )
			{
				videoProcess.CleanTemporaryFile(result.ResultPath, result.ResultPathType);
				result = await videoProcess.RunTileGrid(singleSubPath, fileHash, grid);
			}
		}

		if ( !result.IsSuccess || result.ResultPath == null )
		{
			return ErrorGenerationResultModel.FailedResult(biggestThumbnailSize,
				singleSubPath, fileHash, true, imageFormat, true, result.ErrorMessage!);
		}

		var service = new ImageProviderFactory(selectorStorage, logger)
			.CreateResizeThumbnailFromSourceImageHelper();
		var generationResult = await service.ResizeThumbnailFromSourceImage(result.ResultPath,
			result.ResultPathType,
			ThumbnailNameHelper.GetSize(biggestThumbnailSize), fileHash,
			imageFormat);

		videoProcess.CleanTemporaryFile(result.ResultPath, result.ResultPathType);
		return generationResult;
	}

	/// <summary>
	///     A frame that is smaller than the image is only the first tile of a grid
	/// </summary>
	private ImageTileGrid? GetMissingTileGrid(string singleSubPath, VideoResult frame)
	{
		var metaData = new ReadMetaExif(
				selectorStorage.Get(SelectorStorage.StorageServices.SubPath), appSettings, logger)
			.ReadExifFromFile(singleSubPath);

		using var stream = selectorStorage
			.Get(frame.ResultPathType ?? SelectorStorage.StorageServices.Temporary)
			.ReadStream(frame.ResultPath!);
		using var codec = SKCodec.Create(stream);
		return codec == null
			? null
			: ImageTileGrid.FromTileSize(metaData.ImageWidth, metaData.ImageHeight,
				codec.Info.Width, codec.Info.Height);
	}
}
