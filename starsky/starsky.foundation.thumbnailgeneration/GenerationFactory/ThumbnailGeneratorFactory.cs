using starsky.foundation.injection;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.EmbeddedRawThumbnail.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Interfaces;
using starsky.foundation.video.Process.Interfaces;
using starsky.foundation.video.Process.Types;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory;

/// <summary>
///     Please use IThumbnailService
/// </summary>
/// <param name="selectorStorage">storage</param>
/// <param name="logger">logger</param>
/// <param name="videoProcess">video</param>
/// <param name="nativePreviewThumbnailGenerator">native</param>
/// <param name="embeddedRawThumbnailGenerator">embedded</param>
/// <param name="openStreetMapTileClient">map background of gpx thumbnails (optional)</param>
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
	AppSettings? appSettings = null,
	IOpenStreetMapTileClient? openStreetMapTileClient = null) : IThumbnailGeneratorFactory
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
			// The operating system decoder is faster and color managed; the managed one is the fallback
			return new CompositeThumbnailGenerator(
			[
				nativePreviewThumbnailGenerator,
				new HeifDecodeThumbnailGenerator(selectorStorage, logger,
					appSettings ?? new AppSettings())
			], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionImageAvif(filePath) )
		{
			// SkiaSharp has no AV1 decoder; ffmpeg covers the systems without an OS decoder
			return new CompositeThumbnailGenerator(
			[
				nativePreviewThumbnailGenerator,
				new FfmpegVideoThumbnailGenerator(selectorStorage, videoProcess, logger,
					ExtensionRolesHelper.IsExtensionImageAvif)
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

		if ( ExtensionRolesHelper.IsExtensionAudioSupported(filePath) )
		{
			// Album art when the file has it, otherwise a waveform
			return new CompositeThumbnailGenerator(
			[
				new FfmpegAudioThumbnailGenerator(selectorStorage, videoProcess, logger,
					VideoProcessTypes.AudioCoverArt),
				new FfmpegAudioThumbnailGenerator(selectorStorage, videoProcess, logger,
					VideoProcessTypes.AudioWaveform)
			], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionForceGpx(filePath) )
		{
			return new CompositeThumbnailGenerator(
				[new GpxThumbnailGenerator(selectorStorage, logger, openStreetMapTileClient, appSettings)], logger);
		}

		if ( ExtensionRolesHelper.IsExtensionRawThumbnailSupported(filePath) )
		{
			// Cheap previews first; decoding the sensor data is the last resort
			return new CompositeThumbnailGenerator(
			[
				embeddedRawThumbnailGenerator,
				nativePreviewThumbnailGenerator,
				new RawDecodeThumbnailGenerator(selectorStorage, logger,
					appSettings ?? new AppSettings())
			], logger);
		}

		return new NotSupportedFallbackThumbnailGenerator();
	}
}
