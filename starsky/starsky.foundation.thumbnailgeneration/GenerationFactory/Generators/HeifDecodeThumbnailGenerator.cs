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
using starsky.foundation.heifdecode;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Shared;
using starsky.foundation.thumbnailgeneration.Models;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

/// <summary>
///     Thumbnails from a HEIC/HEIF file decoded by the managed HEVC decoder
///     (starsky.foundation.heifdecode); works where no operating system decoder exists.
///     Unsupported or corrupt files fail, so a composite generator can try the next source.
/// </summary>
public class HeifDecodeThumbnailGenerator(
	ISelectorStorage selectorStorage,
	IWebLogger logger,
	AppSettings appSettings)
	: IThumbnailGenerator
{
	private const int JpegQuality = 90;

	// A hostile file can be valid but very expensive; stop it so it does not hold a decode slot
	private static readonly TimeSpan DecodeTimeout = TimeSpan.FromSeconds(60);

	// A decode holds several full-size buffers and uses all cores for the tiles, so a bulk
	// import must not run them all at once
	private static readonly SemaphoreSlim DecodeLimit =
		new(Math.Max(1, Environment.ProcessorCount / 4));

	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat, List<ThumbnailSize> thumbnailSizes)
	{
		if ( appSettings.HeifDecodeThumbnail != true ||
		     !ExtensionRolesHelper.IsExtensionImageHeic(singleSubPath) )
		{
			// Empty result: a composite moves on to its next generator
			return [];
		}

		return await new SharedGenerate(selectorStorage, logger).GenerateThumbnail(
			ResizeFromDecodedHeif, ExtensionRolesHelper.IsExtensionImageHeic,
			singleSubPath, fileHash, imageFormat, thumbnailSizes);
	}

	private async Task<GenerationResultModel> ResizeFromDecodedHeif(
		ThumbnailSize biggestThumbnailSize, string singleSubPath, string fileHash,
		ThumbnailImageFormat imageFormat)
	{
		var tempPath = $"/heifdecode_{fileHash}.jpg";
		var tempStorage = selectorStorage.Get(SelectorStorage.StorageServices.Temporary);
		try
		{
			var source = selectorStorage.Get(SelectorStorage.StorageServices.SubPath);
			using var stream = source.ReadStream(singleSubPath);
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
			return await resizeHelper.ResizeThumbnailFromSourceImage(tempPath,
				SelectorStorage.StorageServices.Temporary,
				ThumbnailNameHelper.GetSize(biggestThumbnailSize), fileHash, imageFormat);
		}
		catch ( Exception exception )
		// Corrupt files end in InvalidData/NotSupported; also an OutOfMemory, a timeout or any
		// other failure is a failed file, not a reason to take down the whole thumbnail run
		{
			// Not an error to log loudly: the composite moves on to the next generator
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

	internal static byte[] RenderJpeg(byte[] heifFile,
		CancellationToken token = default)
	{
		using var deadline = HeifDeadline.Begin(token);
		var image = HeifDecoder.Decode(heifFile);
		using var bitmap = new SKBitmap(image.Width, image.Height, SKColorType.Rgba8888,
			SKAlphaType.Opaque);
		// Write straight into the bitmap: no extra full-size RGBA copy
		var rgba = bitmap.GetPixelSpan();
		for ( int i = 0, o = 0; i < image.Rgb.Length; i += 3, o += 4 )
		{
			rgba[o] = image.Rgb[i];
			rgba[o + 1] = image.Rgb[i + 1];
			rgba[o + 2] = image.Rgb[i + 2];
			rgba[o + 3] = 255;
		}

		using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
		return encoded.ToArray();
	}
}
