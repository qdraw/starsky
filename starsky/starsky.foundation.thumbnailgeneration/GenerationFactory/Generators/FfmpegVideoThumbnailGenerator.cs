using System.Collections.Generic;
using System.Threading.Tasks;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Shared;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Testers;
using starsky.foundation.thumbnailgeneration.Models;
using starsky.foundation.video.Process.Interfaces;
using starsky.foundation.video.Process.Types;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

/// <summary>
///     Thumbnail from the first frame that ffmpeg decodes: videos, and still images that
///     only ffmpeg can read (pass isExtensionSupported for those)
/// </summary>
public class FfmpegVideoThumbnailGenerator(
	ISelectorStorage selectorStorage,
	IVideoProcess videoProcess,
	IWebLogger logger,
	PreflightThumbnailGeneration.IsExtensionSupportedDelegate? isExtensionSupported = null)
	: IThumbnailGenerator
{
	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat,
		List<ThumbnailSize> thumbnailSizes)
	{
		return await new SharedGenerate(selectorStorage, logger).GenerateThumbnail(
			ResizeThumbnailFromSourceImage,
			isExtensionSupported ?? ExtensionRolesHelper.IsExtensionVideoSupported,
			singleSubPath, fileHash,
			imageFormat, thumbnailSizes);
	}

	private async Task<GenerationResultModel> ResizeThumbnailFromSourceImage(
		ThumbnailSize biggestThumbnailSize, string singleSubPath, string fileHash,
		ThumbnailImageFormat imageFormat)
	{
		var result = await videoProcess.RunVideo(singleSubPath, fileHash,
			VideoProcessTypes.Thumbnail);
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

		videoProcess.CleanTemporaryFile(result.ResultPath,
			result.ResultPathType);
		return generationResult;
	}
}
