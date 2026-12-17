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
using starsky.foundation.thumbnailgeneration.Models;
using starsky.foundation.video.Process.Interfaces;
using starsky.foundation.video.Process.Types;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

/// <summary>
///     Audio thumbnail: embedded cover art or a rendered waveform, chosen by the process type
/// </summary>
public class FfmpegAudioThumbnailGenerator(
	ISelectorStorage selectorStorage,
	IVideoProcess videoProcess,
	IWebLogger logger,
	VideoProcessTypes processType)
	: IThumbnailGenerator
{
	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat,
		List<ThumbnailSize> thumbnailSizes)
	{
		return await new SharedGenerate(selectorStorage, logger).GenerateThumbnail(
			ResizeThumbnailFromSourceImage, ExtensionRolesHelper.IsExtensionAudioSupported,
			singleSubPath, fileHash,
			imageFormat, thumbnailSizes);
	}

	private async Task<GenerationResultModel> ResizeThumbnailFromSourceImage(
		ThumbnailSize biggestThumbnailSize, string singleSubPath, string fileHash,
		ThumbnailImageFormat imageFormat)
	{
		var result = await videoProcess.RunVideo(singleSubPath, fileHash,
			processType);
		if ( !result.IsSuccess || result.ResultPath == null )
		{
			return ErrorGenerationResultModel.FailedResult(biggestThumbnailSize,
				singleSubPath, fileHash, true, imageFormat,
				processType != VideoProcessTypes.AudioCoverArt, result.ErrorMessage!);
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
