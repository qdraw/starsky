using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using starsky.Attributes;
using starsky.feature.realtime.Interface;
using starsky.foundation.database.Helpers;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.http.Streaming;
using starsky.foundation.import.Interfaces;
using starsky.foundation.import.Models;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Helpers;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.sync.SyncServices;
using starsky.foundation.thumbnailmeta.Interfaces;
using starsky.Helpers;

namespace starsky.Controllers;

[Authorize] // <- should be logged in!
[SuppressMessage("Usage", "S5693:Make sure the content " +
						  "length limit is safe here", Justification = "Is checked")]
public sealed class UploadController : Controller
{
	private readonly AppSettings _appSettings;
	private readonly IStorage _iHostStorage;
	private readonly IImport _import;
	private readonly IStorage _iStorage;
	private readonly IWebLogger _logger;
	private readonly IMetaExifThumbnailService _metaExifThumbnailService;
	private readonly IMetaUpdateStatusThumbnailService _metaUpdateStatusThumbnailService;
	private readonly IQuery _query;
	private readonly IRealtimeConnectionsService _realtimeService;
	private readonly ISelectorStorage _selectorStorage;

	[SuppressMessage("Usage",
		"S107: Constructor has 8 parameters, which is greater than the 7 authorized")]
	public UploadController(IImport import, AppSettings appSettings,
		ISelectorStorage selectorStorage, IQuery query,
		IRealtimeConnectionsService realtimeService, IWebLogger logger,
		IMetaExifThumbnailService metaExifThumbnailService,
		IMetaUpdateStatusThumbnailService metaUpdateStatusThumbnailService)
	{
		_appSettings = appSettings;
		_import = import;
		_query = query;
		_selectorStorage = selectorStorage;
		_iStorage = selectorStorage.Get(SelectorStorage.StorageServices.SubPath);
		_iHostStorage = selectorStorage.Get(SelectorStorage.StorageServices.HostFilesystem);
		_realtimeService = realtimeService;
		_logger = logger;
		_metaExifThumbnailService = metaExifThumbnailService;
		_metaUpdateStatusThumbnailService =
			metaUpdateStatusThumbnailService;
	}

	/// <summary>
	///     Upload to specific folder (does not check if already has been imported)
	///     Use the header 'to' to determine the location to where to upload
	///     Add header 'filename' when uploading direct without form
	///     Add header 'overwrite: true' to replace an existing file with the same name;
	///     by default the new file gets a suffix (_1, _2 ...)
	///     (ActionResult UploadToFolder)
	/// </summary>
	/// <response code="200">done</response>
	/// <response code="404">folder not found</response>
	/// <response code="415">Wrong input (e.g. wrong extenstion type)</response>
	/// <response code="400">missing 'to' header</response>
	/// <returns>the ImportIndexItem of the imported files </returns>
	[HttpPost("/api/upload")]
	[DisableFormValueModelBinding]
	[RequestFormLimits(MultipartBodyLengthLimit = ChunkedUploadHelper.MaxChunkBytes)]
	[RequestSizeLimit(ChunkedUploadHelper.MaxChunkBytes)] // 100 MB, larger files use the chunk endpoint
	[ProducesResponseType(typeof(List<ImportIndexItem>), 200)] // yes
	[ProducesResponseType(typeof(string), 400)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 404)]
	[ProducesResponseType(typeof(List<ImportIndexItem>),
		415)] // Wrong input (e.g. wrong extenstion type)
	[Produces("application/json")]
	[SuppressMessage("Usage", "S6932: Use model binding instead of accessing the raw request data")]
	public async Task<IActionResult> UploadToFolder()
	{
		var to = Request.Headers["to"].ToString();

		if ( string.IsNullOrWhiteSpace(to) )
		{
			_logger.LogInformation("[UploadToFolder] Missing 'to' header in request");
			return BadRequest("missing 'to' header");
		}

		var parentDirectory = GetParentDirectoryFromRequestHeader();
		_logger.LogInformation($"[UploadToFolder] Upload Start to: {parentDirectory}");

		if ( parentDirectory == null )
		{
			return NotFound(new ImportIndexItem { Status = ImportStatus.ParentDirectoryNotFound });
		}

		var tempImportPaths = await Request.StreamFile(_appSettings, _selectorStorage);
		return await UploadTempPaths(tempImportPaths, parentDirectory);
	}

	/// <summary>
	///     Upload in multiple requests, for proxies with a request limit (e.g. Cloudflare 100 MB).
	///     Send every chunk (max 100 MB) as the raw body (content-type application/octet-stream)
	///     with the headers 'to', 'upload-id', 'chunk-index' (0-based), 'chunk-total' and 'filename'.
	///     The header 'file-sha256' (hex) is required on the last chunk to verify the merged file;
	///     the optional header 'file-size' is verified as well.
	///     The optional header 'overwrite: true' (read on the last chunk) replaces an existing file
	///     with the same name; by default the new file gets a suffix (_1, _2 ...).
	///     When the last chunk has arrived the file is merged and the normal upload runs.
	/// </summary>
	/// <response code="200">done</response>
	/// <response code="202">chunk stored, waiting for the other chunks</response>
	/// <response code="400">missing or invalid headers</response>
	/// <response code="404">folder not found</response>
	/// <response code="413">chunk or file too large</response>
	/// <response code="429">too many unfinished uploads</response>
	/// <response code="415">Wrong input (e.g. wrong extension type)</response>
	/// <response code="422">merged file is not complete or does not match size/checksum</response>
	/// <returns>the ImportIndexItem of the uploaded files, or progress while incomplete</returns>
	[HttpPost("/api/upload/chunk")]
	[DisableFormValueModelBinding]
	[RequestFormLimits(MultipartBodyLengthLimit = ChunkedUploadHelper.MaxChunkBytes)]
	[RequestSizeLimit(ChunkedUploadHelper.MaxChunkBytes)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 200)]
	[ProducesResponseType(typeof(ChunkedUploadResult), 202)]
	[ProducesResponseType(typeof(string), 400)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 404)]
	[ProducesResponseType(typeof(string), 413)]
	[ProducesResponseType(typeof(string), 429)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 415)]
	[ProducesResponseType(typeof(string), 422)]
	[Produces("application/json")]
	[SuppressMessage("Usage", "S6932: Use model binding instead of accessing the raw request data")]
	public async Task<IActionResult> UploadChunkToFolder()
	{
		if ( string.IsNullOrWhiteSpace(Request.Headers["to"].ToString()) )
		{
			return BadRequest("missing 'to' header");
		}

		var parentDirectory = GetParentDirectoryFromRequestHeader();
		if ( parentDirectory == null )
		{
			return NotFound(new ImportIndexItem { Status = ImportStatus.ParentDirectoryNotFound });
		}

		var chunk = await Request.AddChunkAsync(_appSettings,
			User.Identity?.Name ?? string.Empty, Request.Headers["to"].ToString(),
			HttpContext.RequestAborted);
		if ( chunk.Status != ChunkedUploadStatus.Complete )
		{
			return ChunkedUploadResponse.ToActionResult(this, chunk);
		}

		return await UploadTempPaths([chunk.MergedFilePath!], parentDirectory);
	}

	[SuppressMessage("Usage", "S6932: Use model binding instead of accessing the raw request data")]
	private async Task<IActionResult> UploadTempPaths(List<string> tempImportPaths,
		string parentDirectory)
	{
		try
		{
			tempImportPaths = await ZipExpandHelper.ExpandAsync(tempImportPaths, _appSettings,
				HttpContext.RequestAborted);
		}
		catch ( InvalidDataException exception )
		{
			_logger.LogInformation($"[UploadController] zip rejected: {exception.Message}");
			return StatusCode(415, exception.Message);
		}

		if ( tempImportPaths.Count == 0 )
		{
			return StatusCode(415, "no supported files found");
		}

		var overwriteExisting = Request.Headers.TryGetValue("overwrite", out var overwriteHeader) &&
								bool.TryParse(overwriteHeader.ToString(), out var overwrite) &&
								overwrite;

		var fileIndexResultsList = await _import.Preflight(tempImportPaths,
			new ImportSettingsModel { IndexMode = false });
		// fail/pass, right type, string=subPath, string?2= error reason
		var metaResultsList = new List<(bool, bool, string, string?)>();

		for ( var i = 0; i < fileIndexResultsList.Count; i++ )
		{
			if ( fileIndexResultsList[i].Status != ImportStatus.Ok )
			{
				// rejected files would otherwise stay in the temp folder (up to 20 GB when chunked)
				DeleteTempFileWithFolder(tempImportPaths[i]);
				continue;
			}

			var tempFileStream = _iHostStorage.ReadStream(tempImportPaths[i]);

			var fileName = Path.GetFileName(tempImportPaths[i]);

			// Names come from the client or from a zip archive, so by default a photo
			// that is already there is never replaced; the client has to ask for it
			if ( !overwriteExisting )
			{
				fileName = UniqueFileName(parentDirectory, fileName);
			}

			// subPath is always unix style
			var subPath = PathHelper.AddSlash(parentDirectory) + fileName;
			if ( parentDirectory == "/" )
			{
				subPath = parentDirectory + fileName;
			}

			// to get the output in the result right
			fileIndexResultsList[i].FileIndexItem!.FileName = fileName;
			fileIndexResultsList[i].FileIndexItem!.ParentDirectory = parentDirectory;
			fileIndexResultsList[i].FilePath = subPath;
			// Do sync action before writing it down
			fileIndexResultsList[i].FileIndexItem =
				await SyncItem(fileIndexResultsList[i].FileIndexItem!);

			var writeStatus =
				await _iStorage.WriteStreamAsync(tempFileStream, subPath + ".tmp");
			// Is already flushed / disposed when the stream is written

			// to avoid partly written stream to be read by an other application
			_iStorage.FileDelete(subPath);
			_iStorage.FileMove(subPath + ".tmp", subPath);
			_logger.LogInformation($"[UploadController] write {subPath} is {writeStatus}");

			// clear directory cache
			_query.RemoveCacheParentItem(subPath);

			var deleteStatus = _iHostStorage.FileDelete(tempImportPaths[i]);
			_logger.LogInformation(
				$"[UploadController] delete {tempImportPaths[i]} is {deleteStatus}");

			DeleteParentFolder(tempImportPaths[i]);

			metaResultsList.Add(await _metaExifThumbnailService.AddMetaThumbnail(subPath,
				fileIndexResultsList[i].FileIndexItem!.FileHash!));
		}

		// send all uploads as list
		var socketResult = fileIndexResultsList
			.Where(p => p.Status == ImportStatus.Ok)
			.Select(item => item.FileIndexItem).Cast<FileIndexItem>().ToList();

		var webSocketResponse = new ApiNotificationResponseModel<List<FileIndexItem>>(
			socketResult, ApiNotificationType.UploadFile);
		await _realtimeService.NotificationToAllAsync(webSocketResponse,
			CancellationToken.None);

		await _metaUpdateStatusThumbnailService.UpdateStatusThumbnail(metaResultsList);

		// Wrong input (extension is not allowed)
		if ( fileIndexResultsList.TrueForAll(p => p.Status == ImportStatus.FileError) )
		{
			_logger.LogInformation($"Wrong input extension is not allowed" +
								   $" {string.Join(",", fileIndexResultsList.Select(p => p.FilePath))}");
			Response.StatusCode = 415;
		}

		return Json(fileIndexResultsList);
	}

	/// <summary>
	///     Adds _1, _2 ... until no file or temp file with this name exists in the folder
	/// </summary>
	internal string UniqueFileName(string parentDirectory, string fileName)
	{
		var folder = parentDirectory == "/" ? "/" : PathHelper.AddSlash(parentDirectory);
		var candidate = fileName;
		var name = Path.GetFileNameWithoutExtension(fileName);
		var extension = Path.GetExtension(fileName);
		var counter = 1;
		while ( FileOrTempExists(folder, candidate) )
		{
			candidate = $"{name}_{counter++}{extension}";
		}

		return candidate;
	}

	private bool FileOrTempExists(string folder, string fileName)
	{
		return _iStorage.ExistFile(folder + fileName) ||
			   _iStorage.ExistFile(folder + fileName + ".tmp");
	}

	private void DeleteTempFileWithFolder(string tempPath)
	{
		_iHostStorage.FileDelete(tempPath);
		DeleteParentFolder(tempPath);
	}

	/// <summary>
	///     Every temp file has its own 'stream_' folder; never remove the temp folder itself
	/// </summary>
	internal void DeleteParentFolder(string tempPath)
	{
		var parentPath = Directory.GetParent(tempPath)?.FullName;
		// TempFolder ends with a directory separator, the parent does not
		if ( !string.IsNullOrEmpty(parentPath) &&
			 Path.TrimEndingDirectorySeparator(parentPath) !=
			 Path.TrimEndingDirectorySeparator(_appSettings.TempFolder) )
		{
			_iHostStorage.FolderDelete(parentPath);
		}
	}

	/// <summary>
	///     Perform database updates
	/// </summary>
	/// <param name="metaDataItem">to update to</param>
	/// <returns>updated item</returns>
	private async Task<FileIndexItem> SyncItem(FileIndexItem metaDataItem)
	{
		var itemFromDatabase = await _query.GetObjectByFilePathAsync(metaDataItem.FilePath!);
		if ( itemFromDatabase == null )
		{
			AddOrRemoveXmpSidecarFileToDatabase(metaDataItem);
			await _query.AddItemAsync(metaDataItem);
			return metaDataItem;
		}

		FileIndexCompareHelper.Compare(itemFromDatabase, metaDataItem);
		if ( RemoveOutdatedTrashTag(itemFromDatabase, metaDataItem) )
		{
			await RemoveTrashTagFromXmpSidecarAsync(itemFromDatabase.FilePath!);
		}

		AddOrRemoveXmpSidecarFileToDatabase(metaDataItem);

		await _query.UpdateItemAsync(itemFromDatabase);
		return itemFromDatabase;
	}

	/// <summary>
	///     The record can still be tagged as trash from an earlier file at this path. Compare keeps
	///     the old tags when the new file has none, which would hide the upload as trash.
	/// </summary>
	/// <returns>true when the record was tagged as trash and no longer is</returns>
	private static bool RemoveOutdatedTrashTag(FileIndexItem itemFromDatabase,
		FileIndexItem uploadedItem)
	{
		if ( uploadedItem.Tags?.Contains(TrashKeyword.TrashKeywordString) == true )
		{
			return false;
		}

		var keywords = HashSetHelper.StringToHashSet(itemFromDatabase.Tags ?? string.Empty);
		if ( !keywords.Remove(TrashKeyword.TrashKeywordString) )
		{
			return false;
		}

		itemFromDatabase.Tags = HashSetHelper.HashSetToString(keywords);
		return true;
	}

	/// <summary>
	///     For these file types the sidecar of the earlier file stays on disk, and reading its
	///     trash tag later would hide the upload again. Other types (e.g. jpg) don't own the
	///     sidecar next to them: it belongs to the raw file with the same name.
	/// </summary>
	private async Task RemoveTrashTagFromXmpSidecarAsync(string subPath)
	{
		var xmpSubPath = ExtensionRolesHelper.ReplaceExtensionWithXmp(subPath);
		if ( !ExtensionRolesHelper.IsExtensionForceXmp(subPath) ||
			 !_iStorage.ExistFile(xmpSubPath) )
		{
			return;
		}

		var xmp = await StreamToStringHelper.StreamToStringAsync(
			_iStorage.ReadStream(xmpSubPath));
		if ( !IsValidXml(xmp) )
		{
			return;
		}

		var document = XDocument.Parse(xmp, LoadOptions.PreserveWhitespace);
		var trashKeywords = document.Descendants()
			.Where(p => p.Name.LocalName == "li" &&
						p.Value == TrashKeyword.TrashKeywordString &&
						p.Ancestors().Any(a => a.Name.LocalName == "subject"))
			.ToList();
		if ( trashKeywords.Count == 0 )
		{
			return;
		}

		trashKeywords.ForEach(p => p.Remove());

		using var stream = new MemoryStream(
			Encoding.UTF8.GetBytes(document.ToString(SaveOptions.DisableFormatting)));
		await _iStorage.WriteStreamAsync(stream, xmpSubPath);
	}

	private void AddOrRemoveXmpSidecarFileToDatabase(FileIndexItem metaDataItem)
	{
		if ( _iStorage.ExistFile(ExtensionRolesHelper.ReplaceExtensionWithXmp(metaDataItem
				.FilePath)) )
		{
			metaDataItem.AddSidecarExtension("xmp");
			return;
		}

		metaDataItem.RemoveSidecarExtension("xmp");
	}

	/// <summary>
	///     Check if xml can be parsed
	///     Used by sidecar upload
	/// </summary>
	/// <param name="xml">string with xml</param>
	/// <returns>true when parsed</returns>
	private bool IsValidXml(string xml)
	{
		try
		{
			// ReSharper disable once ReturnValueOfPureMethodIsNotUsed
			XDocument.Parse(xml);
			return true;
		}
		catch
		{
			_logger.LogInformation("[IsValidXml] non valid xml");
			return false;
		}
	}

	/// <summary>
	///     Upload sidecar file to specific folder (does not check if already has been imported)
	///     Use the header 'to' to determine the location to where to upload
	///     Add header 'filename' when uploading direct without form
	///     (ActionResult UploadToFolderSidecarFile)
	/// </summary>
	/// <response code="200">done</response>
	/// <response code="404">parent folder not found</response>
	/// <response code="415">Wrong input (e.g. wrong extenstion type)</response>
	/// <response code="400">missing 'to' header</response>
	/// <returns>the ImportIndexItem of the imported files </returns>
	[HttpPost("/api/upload-sidecar")]
	[DisableFormValueModelBinding]
	[RequestFormLimits(MultipartBodyLengthLimit = 3_000_000)]
	[RequestSizeLimit(3_000_000)] // in bytes, 3 MB
	[ProducesResponseType(typeof(List<ImportIndexItem>), 200)] // yes
	[ProducesResponseType(typeof(string), 400)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 404)] // parent dir not found
	[ProducesResponseType(typeof(List<ImportIndexItem>),
		415)] // Wrong input (e.g. wrong extenstion type)
	[Produces("application/json")]
	[SuppressMessage("Usage", "S6932: Use model binding instead of accessing the raw request data")]
	public async Task<IActionResult> UploadToFolderSidecarFile()
	{
		var to = Request.Headers["to"].ToString();
		if ( string.IsNullOrWhiteSpace(to) )
		{
			return BadRequest("missing 'to' header");
		}

		_logger.LogInformation($"[UploadToFolderSidecarFile] to:{to}");

		var parentDirectory = GetParentDirectoryFromRequestHeader();
		if ( parentDirectory == null )
		{
			return NotFound(new ImportIndexItem());
		}

		var tempImportPaths = await Request.StreamFile(_appSettings, _selectorStorage);

		var importedList = new List<string>();
		foreach ( var tempImportSinglePath in tempImportPaths )
		{
			var data = await StreamToStringHelper.StreamToStringAsync(
				_iHostStorage.ReadStream(tempImportSinglePath));
			if ( !IsValidXml(data) )
			{
				continue;
			}

			var fileName = Path.GetFileName(tempImportSinglePath);

			// Valid XML alone is not enough: the name comes from the client, so without this
			// check an existing photo or other file could be overwritten with XML
			if ( !ExtensionRolesHelper.IsExtensionSidecar(fileName) )
			{
				_logger.LogInformation($"[UploadToFolderSidecarFile] not a sidecar: {fileName}");
				_iHostStorage.FileDelete(tempImportSinglePath);
				continue;
			}

			var tempFileStream = _iHostStorage.ReadStream(tempImportSinglePath);

			var subPath = PathHelper.AddSlash(parentDirectory) + fileName;
			if ( parentDirectory == "/" )
			{
				subPath = parentDirectory + fileName;
			}

			if ( _appSettings.UseDiskWatcher == false )
			{
				await new SyncSingleFile(_appSettings, _query,
					_iStorage, null!, _logger).UpdateSidecarFile(subPath);
			}

			await _iStorage.WriteStreamAsync(tempFileStream, subPath);
			await tempFileStream.DisposeAsync();
			importedList.Add(subPath);

			var deleteStatus = _iHostStorage.FileDelete(tempImportSinglePath);
			_logger.LogInformation($"delete {tempImportSinglePath} is {deleteStatus}");
		}

		if ( importedList.Count == 0 )
		{
			Response.StatusCode = 415;
		}

		return Json(importedList);
	}

	[SuppressMessage("Usage", "S6932: Use model binding instead of accessing the raw request data")]
	internal string? GetParentDirectoryFromRequestHeader()
	{
		var to = Request.Headers["to"].ToString();
		if ( to == "/" )
		{
			return "/";
		}

		// only used for direct import
		if ( _iStorage.ExistFolder(FilenamesHelper.GetParentPath(to)) &&
			 FilenamesHelper.IsValidFileName(FilenamesHelper.GetFileName(to)) )
		{
			Request.Headers["filename"] = FilenamesHelper.GetFileName(to);
			return FilenamesHelper.GetParentPath(PathHelper.RemoveLatestSlash(to));
		}

		// ReSharper disable once ConvertIfStatementToReturnStatement
		if ( !_iStorage.ExistFolder(PathHelper.RemoveLatestSlash(to)) )
		{
			return null;
		}

		return PathHelper.RemoveLatestSlash(to);
	}
}
