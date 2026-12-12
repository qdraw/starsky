using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SkiaSharp;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.rawdecode;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Shared;
using starsky.foundation.thumbnailgeneration.Models;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

/// <summary>
///     Thumbnails from the decoded sensor data of a RAW file (starsky.foundation.rawdecode),
///     not from its embedded preview. Unsupported formats fail, so a composite generator can
///     fall back to the embedded preview.
/// </summary>
public class RawDecodeThumbnailGenerator(ISelectorStorage selectorStorage, IWebLogger logger)
	: IThumbnailGenerator
{
	private const int JpegQuality = 90;

	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat, List<ThumbnailSize> thumbnailSizes)
	{
		if ( !ExtensionRolesHelper.IsExtensionRawThumbnailSupported(singleSubPath) )
		{
			return [];
		}

		return await new SharedGenerate(selectorStorage, logger).GenerateThumbnail(
			ResizeFromDecodedRaw, ExtensionRolesHelper.IsExtensionRawThumbnailSupported,
			singleSubPath, fileHash, imageFormat, thumbnailSizes);
	}

	private async Task<GenerationResultModel> ResizeFromDecodedRaw(
		ThumbnailSize biggestThumbnailSize, string singleSubPath, string fileHash,
		ThumbnailImageFormat imageFormat)
	{
		var tempPath = $"/rawdecode_{fileHash}.jpg";
		var tempStorage = selectorStorage.Get(SelectorStorage.StorageServices.Temporary);
		try
		{
			var source = selectorStorage.Get(SelectorStorage.StorageServices.SubPath);
			using var stream = source.ReadStream(singleSubPath);
			using var memory = new MemoryStream();
			await stream.CopyToAsync(memory);

			// CPU heavy; keep it off the request thread
			var jpeg = await Task.Run(() => RenderJpeg(memory.ToArray()));
			using var jpegStream = new MemoryStream(jpeg);
			await tempStorage.WriteStreamAsync(jpegStream, tempPath);

			var resizeHelper = new ImageProviderFactory(selectorStorage, logger)
				.CreateResizeThumbnailFromSourceImageHelper();
			return await resizeHelper.ResizeThumbnailFromSourceImage(tempPath,
				SelectorStorage.StorageServices.Temporary,
				ThumbnailNameHelper.GetSize(biggestThumbnailSize), fileHash, imageFormat);
		}
		catch ( Exception exception ) when ( exception is NotSupportedException
												 or InvalidDataException or IOException
												 or ArgumentException )
		{
			// Not an error to log loudly: the composite falls back to the embedded preview
			return ErrorGenerationResultModel.FailedResult(biggestThumbnailSize, singleSubPath,
				fileHash, false, imageFormat, true, exception.Message);
		}
		finally
		{
			if ( tempStorage.ExistFile(tempPath) )
			{
				tempStorage.FileDelete(tempPath);
			}
		}
	}

	internal static byte[] RenderJpeg(byte[] rawFile)
	{
		var image = RawRenderer.Render(RawDecoder.Decode(rawFile));
		using var bitmap = new SKBitmap(image.Width, image.Height, SKColorType.Rgba8888,
			SKAlphaType.Opaque);
		var rgba = new byte[image.Width * image.Height * 4];
		for ( int i = 0, o = 0; i < image.Pixels.Length; i += 3, o += 4 )
		{
			rgba[o] = image.Pixels[i];
			rgba[o + 1] = image.Pixels[i + 1];
			rgba[o + 2] = image.Pixels[i + 2];
			rgba[o + 3] = 255;
		}

		System.Runtime.InteropServices.Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
		using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
		return encoded.ToArray();
	}
}
