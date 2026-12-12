using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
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
public class RawDecodeThumbnailGenerator(
	ISelectorStorage selectorStorage,
	IWebLogger logger,
	AppSettings appSettings)
	: IThumbnailGenerator
{
	private const int JpegQuality = 90;

	// A hostile file can be valid but very expensive; stop it so it does not hold a decode slot
	private static readonly TimeSpan DecodeTimeout = TimeSpan.FromSeconds(60);

	// A decode holds several full-size buffers (hundreds of MB for a 60 MP file), so a bulk
	// import must not run them all at once
	private static readonly SemaphoreSlim DecodeLimit =
		new(Math.Max(1, Environment.ProcessorCount / 2));

	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat, List<ThumbnailSize> thumbnailSizes)
	{
		if ( appSettings.RawDecodeThumbnail != true ||
			 !ExtensionRolesHelper.IsExtensionRawThumbnailSupported(singleSubPath) )
		{
			// Empty result: a composite moves on to its next generator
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
		GenerationResultModel result;
		try
		{
			var source = selectorStorage.Get(SelectorStorage.StorageServices.SubPath);
			await using var stream = source.ReadStream(singleSubPath);
			// Wait before reading the file, so queued items do not hold their bytes
			await DecodeLimit.WaitAsync();
			byte[] jpeg;
			try
			{
				var bytes = await ReadAllBytes(stream);
				// CPU heavy; keep it off the request thread
				using var timeout = new CancellationTokenSource(DecodeTimeout);
				jpeg = await Task.Run(() => RenderJpeg(bytes, timeout.Token), timeout.Token);
			}
			finally
			{
				DecodeLimit.Release();
			}

			using var jpegStream = new MemoryStream(jpeg);
			await tempStorage.WriteStreamAsync(jpegStream, tempPath);

			var resizeHelper = new ImageProviderFactory(selectorStorage, logger)
				.CreateResizeThumbnailFromSourceImageHelper();
			result = await resizeHelper.ResizeThumbnailFromSourceImage(tempPath,
				SelectorStorage.StorageServices.Temporary,
				ThumbnailNameHelper.GetSize(biggestThumbnailSize), fileHash, imageFormat);
		}
		catch ( Exception exception )
		// Corrupt files can trip index/overflow errors in the hand-written codecs, and a hostile
		// size can end in an OutOfMemory or a timeout: all of these are a failed file, not a
		// reason to take down the whole thumbnail run
		{
			// Not an error to log loudly: the composite falls back to the embedded preview
			result = ErrorGenerationResultModel.FailedResult(biggestThumbnailSize, singleSubPath,
				fileHash, false, imageFormat, true, exception.Message);
		}
		finally
		{
			if ( tempStorage.ExistFile(tempPath) )
			{
				tempStorage.FileDelete(tempPath);
			}
		}

		// Returned after the try so the success path ends normally (and is measurable)
		return result;
	}

	/// <summary>Reads into one exactly sized array when the length is known (no second copy)</summary>
	private static async Task<byte[]> ReadAllBytes(Stream stream)
	{
		if ( stream.CanSeek )
		{
			var bytes = new byte[stream.Length - stream.Position];
			await stream.ReadExactlyAsync(bytes);
			return bytes;
		}

		using var memory = new MemoryStream();
		await stream.CopyToAsync(memory);
		return memory.ToArray();
	}

	internal static byte[] RenderJpeg(byte[] rawFile,
		CancellationToken token = default)
	{
		using var deadline = RawDeadline.Begin(token);
		var image = RawRenderer.Render(RawDecoder.Decode(rawFile));
		using var bitmap = new SKBitmap(image.Width, image.Height, SKColorType.Rgba8888,
			SKAlphaType.Opaque);
		// Write straight into the bitmap: no extra full-size RGBA copy
		var rgba = bitmap.GetPixelSpan();
		for ( int i = 0, o = 0; i < image.Pixels.Length; i += 3, o += 4 )
		{
			rgba[o] = image.Pixels[i];
			rgba[o + 1] = image.Pixels[i + 1];
			rgba[o + 2] = image.Pixels[i + 2];
			rgba[o + 3] = 255;
		}

		using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
		return encoded.ToArray();
	}
}
