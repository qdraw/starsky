using starsky.foundation.injection;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.EmbeddedRawThumbnail.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Interfaces;
using starsky.foundation.video.Process.Interfaces;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory;

/// <summary>
///     Please use IThumbnailService
/// </summary>
/// <param name="selectorStorage">storage</param>
/// <param name="logger">logger</param>
/// <param name="videoProcess">video</param>
/// <param name="nativePreviewThumbnailGenerator">native</param>
/// <param name="embeddedRawThumbnailGenerator">embedded</param>
/// <param name="appSettings">
///     RawDecodeThumbnail turns on decoding of the sensor data, HeifDecodeThumbnail the managed HEIC
///     decoder (optional)
/// </param>
[Service(typeof(IThumbnailGeneratorFactory), InjectionLifetime = InjectionLifetime.Scoped)]
public class ThumbnailGeneratorFactory(
	ISelectorStorage selectorStorage,
	IWebLogger logger,
	IVideoProcess videoProcess,
	INativePreviewThumbnailGenerator nativePreviewThumbnailGenerator,
	IEmbeddedRawThumbnailGenerator embeddedRawThumbnailGenerator,
	AppSettings? appSettings = null) : IThumbnailGeneratorFactory
{
	private readonly ImageProviderFactory _imageProviderFactory = new(selectorStorage, logger);

	public IThumbnailGenerator GetGenerator(string filePath)
	{
		if ( ExtensionRolesHelper.IsExtensionJpeg(filePath) )
		{
			return new CompositeThumbnailGenerator(
			[
				embeddedRawThumbnailGenerator,
				nativePreviewThumbnailGenerator,
				_imageProviderFactory.CreateThumbnailGenerator()
			], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionImageHeic(filePath) )
		{
			if ( appSettings?.HeifDecodeThumbnail == true )
			{
				// The operating system decoder is faster and colour managed; the managed one is the fallback
				return new CompositeThumbnailGenerator(
				[
					nativePreviewThumbnailGenerator,
					new HeifDecodeThumbnailGenerator(selectorStorage, logger)
				], logger);
			}

			return new CompositeThumbnailGenerator(
			[
				nativePreviewThumbnailGenerator
			], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionSkiaSharpThumbnailSupported(filePath) )
		{
			return new CompositeThumbnailGenerator(
			[
				nativePreviewThumbnailGenerator,
				_imageProviderFactory.CreateThumbnailGenerator()
			], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionVideoSupported(filePath) )
		{
			return new CompositeThumbnailGenerator(
				[new FfmpegVideoThumbnailGenerator(selectorStorage, videoProcess, logger)], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionRawThumbnailSupported(filePath) )
		{
			if ( appSettings?.RawDecodeThumbnail == true )
			{
				// Cheap previews first; decoding the sensor data is the last resort
				return new CompositeThumbnailGenerator(
				[
					embeddedRawThumbnailGenerator,
					nativePreviewThumbnailGenerator,
					new RawDecodeThumbnailGenerator(selectorStorage, logger)
				], logger);
			}

			return new CompositeThumbnailGenerator(
			[
				embeddedRawThumbnailGenerator
			], logger);
		}

		return new NotSupportedFallbackThumbnailGenerator();
	}
}
