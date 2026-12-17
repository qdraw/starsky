using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.readmeta.ReadMetaHelpers;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators.Interfaces;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Models;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Shared;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;
using starsky.foundation.thumbnailgeneration.Models;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

/// <summary>
///     Draws the tracks of a gpx file as lines on a landscape 3:2 image. The background is
///     OpenStreetMap when the tile server can be reached (and it is not turned off), else white
/// </summary>
public class GpxThumbnailGenerator(
	ISelectorStorage selectorStorage,
	IWebLogger logger,
	IOpenStreetMapTileClient? tileClient = null,
	AppSettings? appSettings = null)
	: IThumbnailGenerator
{
	/// <summary>
	///     Segments with fewer points are noise (e.g. a GPS fix that was lost directly)
	/// </summary>
	internal const int MinPointsPerSegment = 10;

	internal const string NotEnoughPointsMessage = "Gpx has not enough points for a thumbnail";

	private readonly IStorage _storage =
		selectorStorage.Get(SelectorStorage.StorageServices.SubPath);

	private readonly IStorage _thumbnailStorage =
		selectorStorage.Get(SelectorStorage.StorageServices.Thumbnail);

	public async Task<IEnumerable<GenerationResultModel>> GenerateThumbnail(string singleSubPath,
		string fileHash, ThumbnailImageFormat imageFormat,
		List<ThumbnailSize> thumbnailSizes)
	{
		return await new SharedGenerate(selectorStorage, logger).GenerateThumbnail(
			ResizeThumbnailFromSourceImage, ExtensionRolesHelper.IsExtensionForceGpx,
			singleSubPath, fileHash, imageFormat, thumbnailSizes);
	}

	private async Task<GenerationResultModel> ResizeThumbnailFromSourceImage(
		ThumbnailSize biggestThumbnailSize, string singleSubPath, string fileHash,
		ThumbnailImageFormat imageFormat)
	{
		List<List<starsky.foundation.readmeta.Models.GeoListItem>> segments;
		try
		{
			segments = await new ReadMetaGpx(logger)
				.ReadGpxSegmentsAsync(_storage.ReadStream(singleSubPath), singleSubPath);
		}
		catch ( Exception exception )
		{
			return ErrorGenerationResultModel.FailedResult(biggestThumbnailSize, singleSubPath,
				fileHash, true, imageFormat, true, exception.Message);
		}

		segments = segments.Where(p => p.Count >= MinPointsPerSegment).ToList();
		if ( segments.Count == 0 )
		{
			// Not an error: the item keeps the placeholder icon
			return ErrorGenerationResultModel.FailedResult(biggestThumbnailSize, singleSubPath,
				fileHash, true, imageFormat, false, NotEnoughPointsMessage);
		}

		var width = ThumbnailNameHelper.GetSize(biggestThumbnailSize);
		var fileHashWithExtension = ThumbnailNameHelper.Combine(fileHash,
			biggestThumbnailSize, imageFormat);
		try
		{
			var view = GpxMapView.Create(segments, width);
			var tiles = await GetMapTilesAsync(view);
			using var bitmap = GpxImageRenderer.Render(segments, view, tiles);
			var outputStream = new MemoryStream();
			SkiaImageHelper.Encode(bitmap, imageFormat, outputStream);
			// Disposed in WriteStreamAsync
			await _thumbnailStorage.WriteStreamAsync(outputStream, fileHashWithExtension);
			new RemoveCorruptThumbnail(selectorStorage).RemoveIfCorrupt(fileHashWithExtension);
		}
		catch ( Exception exception )
		{
			new RemoveCorruptThumbnail(selectorStorage).RemoveIfCorrupt(fileHashWithExtension);
			return ErrorGenerationResultModel.FailedResult(biggestThumbnailSize, singleSubPath,
				fileHash, true, imageFormat, true, exception.Message);
		}

		return new GenerationResultModel
		{
			FileHash = ThumbnailNameHelper.RemoveSuffix(fileHash),
			IsNotFound = false,
			SizeInPixels = width,
			Success = true,
			ToGenerate = false,
			SubPath = singleSubPath,
			ImageFormat = imageFormat,
			Size = biggestThumbnailSize,
			ErrorLog = true,
			ErrorMessage = "Ok and written to disk"
		};
	}

	private async Task<Dictionary<MapTileKey, byte[]>?> GetMapTilesAsync(GpxMapView view)
	{
		if ( tileClient == null || appSettings?.GpxThumbnailOpenStreetMap == false )
		{
			return null;
		}

		return await tileClient.GetTilesAsync(view.GetTiles());
	}
}
