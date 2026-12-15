using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using starsky.Attributes;
using starsky.foundation.database.Models;
using starsky.foundation.http.Interfaces;
using starsky.foundation.http.Streaming;
using starsky.foundation.import.Helpers;
using starsky.foundation.import.Interfaces;
using starsky.foundation.import.Models;
using starsky.foundation.import.Services;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Services;
using starsky.foundation.storage.Storage;
using starsky.foundation.worker.Helpers;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;
using starsky.Helpers;

namespace starsky.Controllers;

[Authorize] // <- should be logged in!
[SuppressMessage("Usage", "S5693:Make sure the content " +
						  "length limit is safe here",
	Justification = "Is checked")]
public sealed class ImportController : Controller
{
	private readonly AppSettings _appSettings;
	private readonly IUpdateBackgroundTaskQueue _bgTaskQueue;
	private readonly IStorage _hostFileSystemStorage;
	private readonly IHttpClientHelper _httpClientHelper;
	private readonly IImport _import;
	private readonly IWebLogger _logger;
	private readonly ISelectorStorage _selectorStorage;
	private readonly ITenantSettings _tenantSettings;

	public ImportController(IImport import, AppSettings appSettings,
		IUpdateBackgroundTaskQueue queue,
		IHttpClientHelper httpClientHelper, ISelectorStorage selectorStorage, IWebLogger logger,
		ITenantSettings tenantSettings)
	{
		_tenantSettings = tenantSettings;
		_appSettings = appSettings;
		_import = import;
		_bgTaskQueue = queue;
		_httpClientHelper = httpClientHelper;
		_selectorStorage = selectorStorage;
		_hostFileSystemStorage =
			selectorStorage.Get(SelectorStorage.StorageServices.HostFilesystem);
		_logger = logger;
	}

	/// <summary>
	///     Import a file using the structure format
	/// </summary>
	/// <returns>the ImportIndexItem of the imported files</returns>
	/// <response code="200">done</response>
	/// <response code="206">file already imported</response>
	/// <response code="415">Wrong input (e.g. wrong extenstion type)</response>
	[HttpPost("/api/import")]
	[DisableFormValueModelBinding]
	[Produces("application/json")]
	[RequestFormLimits(MultipartBodyLengthLimit = ChunkedUploadHelper.MaxChunkBytes)]
	[RequestSizeLimit(ChunkedUploadHelper.MaxChunkBytes)] // 100 MB, larger files use the chunk endpoint
	[ProducesResponseType(typeof(List<ImportIndexItem>), 200)] // yes
	[ProducesResponseType(typeof(List<ImportIndexItem>),
		206)] // When all items are already imported
	[ProducesResponseType(typeof(List<ImportIndexItem>),
		415)] // Wrong input (e.g. wrong extenstion type)
	public async Task<IActionResult> IndexPost() // aka ActionResult Import
	{
		var tempImportPaths = await Request.StreamFile(_appSettings, _selectorStorage,
			_tenantSettings.TempFolder);
		return await ImportTempPaths(tempImportPaths);
	}

	/// <summary>
	///     Import in multiple requests, for proxies with a request limit (e.g. Cloudflare 100 MB).
	///     Send every chunk (max 100 MB) as the raw body (content-type application/octet-stream)
	///     with the headers 'upload-id', 'chunk-index' (0-based), 'chunk-total' and 'filename'.
	///     The header 'file-sha256' (hex) is required on the last chunk to verify the merged file;
	///     the optional header 'file-size' is verified as well.
	///     When the last chunk has arrived the file is merged and the normal import runs.
	/// </summary>
	/// <returns>the ImportIndexItem of the imported files, or progress while incomplete</returns>
	/// <response code="200">done</response>
	/// <response code="202">chunk stored, waiting for the other chunks</response>
	/// <response code="206">file already imported</response>
	/// <response code="400">invalid headers</response>
	/// <response code="413">chunk or file too large</response>
	/// <response code="429">too many unfinished uploads</response>
	/// <response code="415">Wrong input (e.g. wrong extension type)</response>
	/// <response code="422">merged file is not complete or does not match size/checksum</response>
	[HttpPost("/api/import/chunk")]
	[DisableFormValueModelBinding]
	[Produces("application/json")]
	[RequestFormLimits(MultipartBodyLengthLimit = ChunkedUploadHelper.MaxChunkBytes)]
	[RequestSizeLimit(ChunkedUploadHelper.MaxChunkBytes)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 200)]
	[ProducesResponseType(typeof(ChunkedUploadResult), 202)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 206)]
	[ProducesResponseType(typeof(string), 400)]
	[ProducesResponseType(typeof(string), 413)]
	[ProducesResponseType(typeof(string), 429)]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 415)]
	[ProducesResponseType(typeof(string), 422)]
	[SuppressMessage("Usage", "S6932: Use model binding instead of accessing the raw request data")]
	public async Task<IActionResult> ImportChunk()
	{
		var chunk = await Request.AddChunkAsync(_tenantSettings.TempFolder,
			User.Identity?.Name ?? string.Empty, string.Empty, HttpContext.RequestAborted);
		if ( chunk.Status != ChunkedUploadStatus.Complete )
		{
			return ChunkedUploadResponse.ToActionResult(this, chunk);
		}

		return await ImportTempPaths([chunk.MergedFilePath!]);
	}

	private async Task<IActionResult> ImportTempPaths(List<string> tempImportPaths)
	{
		try
		{
			tempImportPaths = await ZipExpandHelper.ExpandAsync(tempImportPaths, _tenantSettings.TempFolder,
				HttpContext.RequestAborted);
		}
		catch ( InvalidDataException exception )
		{
			_logger.LogInformation($"[ImportController] zip rejected: {exception.Message}");
			return StatusCode(415, exception.Message);
		}

		if ( tempImportPaths.Count == 0 )
		{
			return StatusCode(415, "no supported files found");
		}

		var importSettings = new ImportSettingsModel(Request);

		var fileIndexResultsList = await _import.Preflight(tempImportPaths, importSettings);

		// Import files >
		var payload = new ImportBackgroundPayload
		{
			TempImportPaths = tempImportPaths,
			ImportSettings = importSettings,
			IsVerbose = _appSettings.IsVerbose()
		};
		await _bgTaskQueue.QueueJobAsync(new BackgroundTaskQueueJob
		{
			MetaData = string.Join(",", tempImportPaths),
			TraceParentId = Activity.Current?.Id,
			PriorityLane = ProcessTaskQueue.PriorityLaneUpdate,
			JobType = ImportBackgroundJobHandler.Import,
			PayloadJson = JsonSerializer.Serialize(payload)
		});

		// When all items are already imported
		if ( importSettings.IndexMode &&
			 fileIndexResultsList.TrueForAll(p => p.Status != ImportStatus.Ok) )
		{
			Response.StatusCode = 206;
		}

		// Wrong input (extension is not allowed)
		// Only treat as wrong input when there are items and all of them are FileError.
		// An empty preflight list should not be considered a wrong input (it may mean nothing to import)
		if ( fileIndexResultsList.Count > 0 &&
		     fileIndexResultsList.TrueForAll(p => p.Status == ImportStatus.FileError) )
		{
			_logger.LogDebug("Wrong input");
			Response.StatusCode = 415;
		}

		return Json(fileIndexResultsList);
	}


	/// <summary>
	///     Import file from web-url (only whitelisted domains) and import this file into the application
	/// </summary>
	/// <param name="fileUrl">the url</param>
	/// <param name="filename">the filename (optional, random used if empty)</param>
	/// <param name="structure">use structure (optional)</param>
	/// <returns></returns>
	/// <response code="200">done</response>
	/// <response code="206">file already imported</response>
	/// <response code="404">the file url is not found or the domain is not whitelisted</response>
	[HttpPost("/api/import/fromUrl")]
	[ProducesResponseType(typeof(List<ImportIndexItem>), 200)] // yes
	[ProducesResponseType(typeof(List<ImportIndexItem>), 206)] // file already imported
	[ProducesResponseType(400)] // bad request
	[ProducesResponseType(404)] // url 404
	[Produces("application/json")]
	public async Task<IActionResult> FromUrl(string fileUrl, string? filename, string structure)
	{
		if ( !ModelState.IsValid )
		{
			return BadRequest("Model invalid");
		}

		filename ??= Base32.Encode(FileHash.GenerateRandomBytes(8)) + ".unknown";

		// I/O function calls should not be vulnerable to path injection attacks
		if ( !Regex.IsMatch(filename, "^[a-zA-Z0-9_\\s\\.]+$",
				 RegexOptions.None, TimeSpan.FromMilliseconds(100)) ||
			 !FilenamesHelper.IsValidFileName(filename) )
		{
			return BadRequest();
		}

		// a folder of its own in the temp folder of the tenant: the name is chosen by the user, it
		// may not replace (or delete) the export or publish zip of anybody else
		var tempImportFullPath = Path.Combine(_tenantSettings.TempFolder,
			"import_" + Base32.Encode(FileHash.GenerateRandomBytes(4)), filename);
		var importSettings = new ImportSettingsModel(Request) { Structure = structure };
		if ( !Uri.TryCreate(fileUrl, UriKind.Absolute, out var fileUri) )
		{
			return BadRequest("'file url' is not a valid url");
		}

		var isDownloaded = await _httpClientHelper.Download(fileUri, tempImportFullPath,
			restricted: true);
		if ( !isDownloaded )
		{
			return NotFound("'file url' not found or domain not allowed " + fileUrl);
		}

		var importedFiles =
			await _import.Importer(new List<string> { tempImportFullPath }, importSettings);
		new RemoveTempAndParentStreamFolderHelper(_hostFileSystemStorage, _tenantSettings)
			.RemoveTempAndParentStreamFolder(tempImportFullPath);

		if ( importedFiles.Count == 0 )
		{
			Response.StatusCode = 206;
		}

		return Json(importedFiles);
	}
}
