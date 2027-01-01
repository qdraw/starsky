using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.Controllers;
using starsky.foundation.database.Data;
using starsky.foundation.database.Models;
using starsky.foundation.database.Query;
using starsky.foundation.import.Services;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Services;
using starsky.foundation.readmeta.Interfaces;
using starsky.foundation.storage.Helpers;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Services;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.Controllers;

[TestClass]
public sealed class UploadControllerTest
{
	private readonly AppSettings _appSettings;
	private readonly Import _import;
	private readonly FakeIStorage _iStorage;
	private readonly Query _query;

	public UploadControllerTest()
	{
		var provider = new ServiceCollection()
			.AddMemoryCache()
			.BuildServiceProvider();
		var memoryCache = provider.GetRequiredService<IMemoryCache>();

		var builderDb = new DbContextOptionsBuilder<ApplicationDbContext>();
		builderDb.UseInMemoryDatabase(nameof(ExportControllerTest));
		var options = builderDb.Options;
		var context = new ApplicationDbContext(options);
		var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
		var services = new ServiceCollection();

		// Fake the readMeta output
		services.AddSingleton<IReadMeta, FakeReadMeta>();

		// Inject Config helper
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		// random config
		var createAnImage = new CreateAnImage();
		_appSettings = new AppSettings { TempFolder = createAnImage.BasePath };
		_query = new Query(context, _appSettings, scopeFactory, new FakeIWebLogger(),
			memoryCache);

		_iStorage = new FakeIStorage(["/", "/test"],
			[createAnImage.DbPath],
			new List<byte[]> { CreateAnImage.Bytes.ToArray() });

		var selectorStorage = new FakeSelectorStorage(_iStorage);

		_import = new Import(selectorStorage, _appSettings, new FakeIImportQuery(),
			new FakeExifTool(_iStorage, _appSettings), _query, new ConsoleWrapper(),
			new FakeIMetaExifThumbnailService(), new FakeIWebLogger(),
			new FakeIThumbnailQuery(), new FakeIReverseGeoCodeService(), memoryCache);

		// Start using dependency injection
		// Add random config to dependency injection
		// build config
		// inject config as object to a service

		// Add Background services
		services.AddSingleton<IHostedService, UpdateBackgroundQueuedHostedService>();
		services.AddSingleton<IUpdateBackgroundTaskQueue, UpdateBackgroundTaskQueue>();

		// build the service
		var serviceProvider = services.BuildServiceProvider();
		// get the service

		serviceProvider.GetRequiredService<IServiceScopeFactory>();
	}

	/// <summary>
	///     Add the file in the underlying request object.
	/// </summary>
	/// <returns>Controller Context with file</returns>
	private static ControllerContext RequestWithFile(byte[]? bytes = null)
	{
		bytes ??= [.. CreateAnImage.Bytes];

		var httpContext = new DefaultHttpContext();
		httpContext.Request.Headers.Append("Content-Type", "application/octet-stream");
		httpContext.Request.Body = new MemoryStream(bytes);

		var actionContext = new ActionContext(httpContext, new RouteData(),
			new ControllerActionDescriptor());
		return new ControllerContext(actionContext);
	}

	[TestMethod]
	public async Task UploadToFolder_NoToHeader_BadRequest()
	{
		var controller =
			new UploadController(_import, _appSettings,
				new FakeSelectorStorage(new FakeIStorage()), _query,
				new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
				new FakeIMetaExifThumbnailService(),
				new FakeIMetaUpdateStatusThumbnailService())
			{
				ControllerContext = { HttpContext = new DefaultHttpContext() }
			};

		var actionResult = await controller.UploadToFolder() as BadRequestObjectResult;

		Assert.AreEqual(400, actionResult?.StatusCode);
	}

	private async Task<List<ImportIndexItem>?> UploadTo(string toPlaceSubPath,
		string? overwrite = null, byte[]? bytes = null)
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile(bytes)
		};
		controller.ControllerContext.HttpContext.Request.Headers["to"] = toPlaceSubPath;
		if ( overwrite != null )
		{
			controller.ControllerContext.HttpContext.Request.Headers["overwrite"] = overwrite;
		}

		var actionResult = await controller.UploadToFolder() as JsonResult;
		return actionResult?.Value as List<ImportIndexItem>;
	}

	[TestMethod]
	public async Task UploadToFolder_ExistingName_DefaultGetsSuffix()
	{
		await UploadTo("/keep01.jpg");
		var second = await UploadTo("/keep01.jpg");

		Assert.AreEqual(ImportStatus.Ok, second?.FirstOrDefault()?.Status);
		Assert.IsTrue(_iStorage.ExistFile("/keep01.jpg"));
		Assert.IsTrue(_iStorage.ExistFile("/keep01_1.jpg"));
	}

	[TestMethod]
	public async Task UploadToFolder_ExistingName_OverwriteHeaderFalseGetsSuffix()
	{
		await UploadTo("/nooverwrite01.jpg");
		await UploadTo("/nooverwrite01.jpg", "false");

		Assert.IsTrue(_iStorage.ExistFile("/nooverwrite01_1.jpg"));
	}

	[TestMethod]
	public async Task UploadToFolder_ExistingName_OverwriteHeaderReplaces()
	{
		await UploadTo("/replace01.jpg");
		await UploadTo("/replace01.jpg", "true");

		Assert.IsTrue(_iStorage.ExistFile("/replace01.jpg"));
		Assert.IsFalse(_iStorage.ExistFile("/replace01_1.jpg"));
	}

	[TestMethod]
	[DataRow("!delete!", "")]
	[DataRow("holiday, !delete!", "holiday")]
	public async Task UploadToFolder_ReplaceTrashedItem_IsNotInTrashAnymore(string oldTags,
		string expectedTags)
	{
		// the database record of a file that was in the trash can outlive that file
		var subPath = $"/trashed{expectedTags}.jpg";
		await _query.AddItemAsync(new FileIndexItem(subPath) { Tags = oldTags });

		// an image without tags of its own
		await UploadTo(subPath, "true", [.. CreateAnImageNoExif.Bytes]);

		var item = await _query.GetObjectByFilePathAsync(subPath);
		Assert.AreEqual(expectedTags, item?.Tags);
	}

	[TestMethod]
	public async Task UploadToFolder_TaggedUpload_RemovesTrashTagFromOldSidecar()
	{
		const string subPath = "/tagged.dng";
		const string xmpSubPath = "/tagged.xmp";
		await _query.AddItemAsync(new FileIndexItem(subPath) { Tags = "!delete!" });

		const string xmp =
			"<x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
			"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
			"<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'>" +
			"<dc:subject><rdf:Bag><rdf:li>!delete!</rdf:li></rdf:Bag>" +
			"</dc:subject></rdf:Description></rdf:RDF></x:xmpmeta>";
		await _iStorage.WriteStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes(xmp)),
			xmpSubPath);

		// an image with tags of its own
		await UploadTo(subPath, "true", [.. CreateAnImage.Bytes]);

		var sidecar = await StreamToStringHelper.StreamToStringAsync(
			_iStorage.ReadStream(xmpSubPath));
		Assert.DoesNotContain(TrashKeyword.TrashKeywordString, sidecar);
		var item = await _query.GetObjectByFilePathAsync(subPath);
		Assert.DoesNotContain(TrashKeyword.TrashKeywordString, item!.Tags!);
	}

	[TestMethod]
	[DataRow("/sidecar.dng", "holiday")]
	[DataRow("/sidecar.jpg", "!delete!,holiday")]
	public async Task UploadToFolder_ReplaceTrashedItem_UpdatesOwnXmpSidecar(string subPath,
		string expectedSidecarTags)
	{
		await _query.AddItemAsync(new FileIndexItem(subPath) { Tags = "!delete!, holiday" });
		const string xmp =
			"<x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
			"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
			"<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'>" +
			"<dc:subject><rdf:Bag><rdf:li>!delete!</rdf:li><rdf:li>holiday</rdf:li></rdf:Bag>" +
			"</dc:subject></rdf:Description></rdf:RDF></x:xmpmeta>";
		await _iStorage.WriteStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes(xmp)),
			"/sidecar.xmp");

		await UploadTo(subPath, "true", [.. CreateAnImageNoExif.Bytes]);

		var sidecar = await StreamToStringHelper.StreamToStringAsync(
			_iStorage.ReadStream("/sidecar.xmp"));
		var keywords = XDocument.Parse(sidecar).Descendants()
			.Where(p => p.Name.LocalName == "li").Select(p => p.Value);
		Assert.AreEqual(expectedSidecarTags, string.Join(",", keywords));
	}

	[TestMethod]
	[DataRow("!delete!", true)]
	[DataRow(null, true)]
	[DataRow("holiday", false)]
	public async Task UploadToFolder_SharedXmpSidecar_KeepsTagOfTrashedNeighbour(
		string? neighbourTags, bool expectedInSidecar)
	{
		// a neighbour without database record is represented by null
		var name = $"/shared_{neighbourTags?.Trim('!') ?? "unindexed"}";
		await _iStorage.WriteStreamAsync(new MemoryStream([.. CreateAnImageNoExif.Bytes]),
			$"{name}.heic");
		if ( neighbourTags != null )
		{
			await _query.AddItemAsync(new FileIndexItem($"{name}.heic") { Tags = neighbourTags });
		}

		const string xmp =
			"<x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
			"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
			"<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'>" +
			"<dc:subject><rdf:Bag><rdf:li>!delete!</rdf:li></rdf:Bag>" +
			"</dc:subject></rdf:Description></rdf:RDF></x:xmpmeta>";
		await _iStorage.WriteStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes(xmp)),
			$"{name}.xmp");
		// the upload replaces an earlier file
		await _query.AddItemAsync(new FileIndexItem($"{name}.dng"));

		await UploadTo($"{name}.dng", "true", [.. CreateAnImageNoExif.Bytes]);

		var sidecar = await StreamToStringHelper.StreamToStringAsync(
			_iStorage.ReadStream($"{name}.xmp"));
		Assert.AreEqual(expectedInSidecar,
			sidecar.Contains(TrashKeyword.TrashKeywordString));
	}

	[TestMethod]
	public async Task UploadToFolder_SidecarUploadedFirst_KeepsItsTrashTag()
	{
		const string xmp =
			"<x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
			"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
			"<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'>" +
			"<dc:subject><rdf:Bag><rdf:li>!delete!</rdf:li></rdf:Bag>" +
			"</dc:subject></rdf:Description></rdf:RDF></x:xmpmeta>";
		await _iStorage.WriteStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes(xmp)),
			"/sidecar-first.xmp");

		await UploadTo("/sidecar-first.dng", "true", [.. CreateAnImageNoExif.Bytes]);

		var sidecar = await StreamToStringHelper.StreamToStringAsync(
			_iStorage.ReadStream("/sidecar-first.xmp"));
		Assert.Contains(TrashKeyword.TrashKeywordString, sidecar);
	}

	[TestMethod]
	public async Task UploadToFolder_DefaultFlow()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile()
		};

		const string toPlaceSubPath = "/yes01.jpg";

		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		var actionResult = await controller.UploadToFolder() as JsonResult;
		var list = actionResult?.Value as List<ImportIndexItem>;

		Assert.AreEqual(ImportStatus.Ok, list?.FirstOrDefault()?.Status);

		var fileSystemResult = _iStorage.ExistFile(toPlaceSubPath);
		Assert.IsTrue(fileSystemResult);

		var queryResult = _query.SingleItem(toPlaceSubPath);
		Assert.AreEqual("Sony", queryResult?.FileIndexItem?.Make);

		await _query.RemoveItemAsync(queryResult?.FileIndexItem!);
	}

	[TestMethod]
	public async Task UploadToFolder_DefaultFlow_ColorClass()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile(CreateAnImageColorClass.Bytes.ToArray())
		};

		const string toPlaceSubPath = "/color-class01.jpg";

		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		var actionResult = await controller.UploadToFolder() as JsonResult;
		var list = actionResult?.Value as List<ImportIndexItem>;

		Assert.AreEqual(ImportStatus.Ok, list?.FirstOrDefault()?.Status);

		var fileSystemResult = _iStorage.ExistFile(toPlaceSubPath);
		Assert.IsTrue(fileSystemResult);

		var queryResult = _query.SingleItem(toPlaceSubPath);

		Assert.AreEqual("Sony", queryResult?.FileIndexItem?.Make);
		Assert.AreEqual(ColorClassParser.Color.Winner, queryResult?.FileIndexItem?.ColorClass);

		await _query.RemoveItemAsync(queryResult?.FileIndexItem!);
	}

	[TestMethod]
	public async Task UploadToFolder_DefaultFlow_ShouldNotOverWriteDatabase()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile()
		};

		const string toPlaceSubPath = "/duplicate_upload/yes01.jpg";
		const string toPlaceFolder = "/duplicate_upload";

		// add to db 
		await _query.AddItemAsync(new FileIndexItem(toPlaceSubPath));

		_iStorage.CreateDirectory(toPlaceFolder);

		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		var actionResult = await controller.UploadToFolder() as JsonResult;
		if ( actionResult == null )
		{
			throw new WebException("actionResult should not be null");
		}

		var list = actionResult.Value as List<ImportIndexItem>;
		if ( list == null )
		{
			throw new WebException("list should not be null");
		}

		Assert.AreEqual(ImportStatus.Ok, list[0].Status);

		var fileSystemResult = _iStorage.ExistFile(toPlaceSubPath);
		Assert.IsTrue(fileSystemResult);

		var getAllFiles = await _query.GetAllFilesAsync(toPlaceFolder);

		// Should not duplicate
		Assert.HasCount(1, getAllFiles);

		var queryResult = _query.SingleItem(toPlaceSubPath);
		Assert.AreEqual("Sony", queryResult?.FileIndexItem?.Make);

		await _query.RemoveItemAsync(queryResult?.FileIndexItem!);
	}

	[TestMethod]
	public async Task UploadToFolder_SidecarListShouldBeUpdated()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile()
		};

		var toPlaceSubPath = "/test_sidecar.dng";
		var toPlaceXmp = "/test_sidecar.xmp";

		await _iStorage.WriteStreamAsync(new MemoryStream(new byte[1]), toPlaceXmp);

		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		await controller.UploadToFolder();

		var queryResult = _query.SingleItem(toPlaceSubPath);

		var sidecarExtList = queryResult?.FileIndexItem?.GetSidecarExtensionsList().ToList();
		Assert.AreEqual(1, sidecarExtList?.Count);
		Assert.AreEqual("xmp", sidecarExtList?[0]);

		await _query.RemoveItemAsync(queryResult?.FileIndexItem!);
	}

	[TestMethod]
	public async Task UploadToFolder_NotFound()
	{
		var controller =
			new UploadController(_import, _appSettings,
				new FakeSelectorStorage(_iStorage), _query,
				new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
				new FakeIMetaExifThumbnailService(),
				new FakeIMetaUpdateStatusThumbnailService())
			{
				ControllerContext = RequestWithFile()
			};
		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			"/not-found"; //Set header

		var actionResult = await controller.UploadToFolder() as NotFoundObjectResult;

		Assert.AreEqual(404, actionResult?.StatusCode);
	}

	[TestMethod]
	public async Task UploadToFolder_UnknownFailFlow()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile()
		};

		controller.ControllerContext.HttpContext.Request.Headers["to"] = "/"; //Set header

		var actionResult = await controller.UploadToFolder() as JsonResult;
		var list = actionResult?.Value as List<ImportIndexItem>;

		Assert.AreEqual(ImportStatus.FileError, list?.FirstOrDefault()?.Status);
	}

	[TestMethod]
	public void GetParentDirectoryFromRequestHeader_InputToAsSubPath()
	{
		var controllerContext = RequestWithFile();
		controllerContext.HttpContext.Request.Headers.Append("to", "/test.jpg");

		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = controllerContext
		};

		var result = controller.GetParentDirectoryFromRequestHeader();
		Assert.AreEqual("/", result);
	}

	[TestMethod]
	public void GetParentDirectoryFromRequestHeader_InputToAsSubPath_TestFolder()
	{
		var controllerContext = RequestWithFile();
		controllerContext.HttpContext.Request.Headers.Append("to", "/test/test.jpg");

		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = controllerContext
		};

		var result = controller.GetParentDirectoryFromRequestHeader();
		Assert.AreEqual("/test", result);
	}

	[TestMethod]
	public void GetParentDirectoryFromRequestHeader_InputToAsSubPath_TestDirectFolder()
	{
		var controllerContext = RequestWithFile();
		controllerContext.HttpContext.Request.Headers.Append("to", "/test/");

		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = controllerContext
		};

		var result = controller.GetParentDirectoryFromRequestHeader();
		Assert.AreEqual("/test", result);
	}

	[TestMethod]
	public void GetParentDirectoryFromRequestHeader_InputToAsSubPath_NonExistFolder()
	{
		var controllerContext = RequestWithFile();
		controllerContext.HttpContext.Request.Headers.Append("to", "/non-exist/test.jpg");

		var controller =
			new UploadController(_import, _appSettings,
				new FakeSelectorStorage(_iStorage), _query,
				new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
				new FakeIMetaExifThumbnailService(),
				new FakeIMetaUpdateStatusThumbnailService())
			{
				ControllerContext = controllerContext
			};

		var result = controller.GetParentDirectoryFromRequestHeader();
		Assert.IsNull(result);
	}

	/// <summary>
	///     Add the file in the underlying request object.
	/// </summary>
	/// <returns>Controller Context with file</returns>
	private static ControllerContext RequestWithSidecar()
	{
		var httpContext = new DefaultHttpContext();
		httpContext.Request.Headers.Append("Content-Type", "application/octet-stream");
		httpContext.Request.Body = new MemoryStream(CreateAnXmp.Bytes.ToArray());

		var actionContext = new ActionContext(httpContext, new RouteData(),
			new ControllerActionDescriptor());
		return new ControllerContext(actionContext);
	}

	[TestMethod]
	public async Task UploadToFolderSidecarFile_DefaultFlow()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithSidecar()
		};

		var toPlaceSubPath = "/yes01.xmp";
		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		var actionResult = await controller.UploadToFolderSidecarFile() as JsonResult;
		var list = actionResult?.Value as List<string>;

		Assert.AreEqual(toPlaceSubPath, list?.FirstOrDefault());
	}

	[TestMethod]
	[DataRow("/not_a_sidecar.jpg")]
	[DataRow("/not_a_sidecar.html")]
	[DataRow("/not_a_sidecar.svg")]
	public async Task UploadToFolderSidecarFile_ValidXmlButNotSidecarExtension_IsRejected(
		string toPlaceSubPath)
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithSidecar()
		};
		controller.ControllerContext.HttpContext.Request.Headers["to"] = toPlaceSubPath;

		var actionResult = await controller.UploadToFolderSidecarFile() as JsonResult;
		var list = actionResult?.Value as List<string>;

		Assert.IsNotNull(list);
		Assert.IsEmpty(list);
		Assert.AreEqual(415, controller.Response.StatusCode);
		Assert.IsFalse(_iStorage.ExistFile(toPlaceSubPath));
	}

	[TestMethod]
	public async Task UploadToFolderSidecarFile_UpdateMainItemWithSidecarRef()
	{
		// it should add a reference to the main item
		var controller = new UploadController(_import,
			new AppSettings { UseDiskWatcher = false },
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithSidecar()
		};

		var dngSubPath = "/UploadToFolderSidecarFile.dng";
		await _query.AddItemAsync(
			new FileIndexItem(dngSubPath));

		var toPlaceSubPath = "/UploadToFolderSidecarFile.xmp";
		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		await controller.UploadToFolderSidecarFile();

		var queryResult = await _query.GetObjectByFilePathAsync(dngSubPath);
		var sidecarExtList = queryResult?.GetSidecarExtensionsList().ToList();
		Assert.AreEqual(1, sidecarExtList?.Count);
		Assert.AreEqual("xmp", sidecarExtList?[0]);
	}

	[TestMethod]
	public async Task UploadToFolderSidecarFile_NoXml_SoIgnore()
	{
		var controller = new UploadController(_import, _appSettings,
			new FakeSelectorStorage(_iStorage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService())
		{
			ControllerContext = RequestWithFile() // < - - - - - - this is not a xml
		};

		var toPlaceSubPath = "/yes01.xmp";
		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			toPlaceSubPath; //Set header

		var actionResult = await controller.UploadToFolderSidecarFile() as JsonResult;
		var list = actionResult?.Value as List<string>;

		Assert.AreEqual(0, list?.Count);
	}

	[TestMethod]
	public async Task UploadToFolderSidecarFile_NotFound()
	{
		var controller =
			new UploadController(_import, _appSettings,
				new FakeSelectorStorage(_iStorage), _query,
				new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
				new FakeIMetaExifThumbnailService(),
				new FakeIMetaUpdateStatusThumbnailService())
			{
				ControllerContext = RequestWithFile()
			};
		controller.ControllerContext.HttpContext.Request.Headers["to"] =
			"/not-found"; //Set header

		var actionResult = await controller.UploadToFolderSidecarFile() as NotFoundObjectResult;

		Assert.AreEqual(404, actionResult?.StatusCode);
	}

	[TestMethod]
	public async Task UploadToFolderSidecarFile_NoToHeader_BadRequest()
	{
		var controller =
			new UploadController(_import, _appSettings,
				new FakeSelectorStorage(new FakeIStorage()), _query,
				new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
				new FakeIMetaExifThumbnailService(),
				new FakeIMetaUpdateStatusThumbnailService())
			{
				ControllerContext = { HttpContext = new DefaultHttpContext() }
			};

		var actionResult =
			await controller.UploadToFolderSidecarFile() as BadRequestObjectResult;

		Assert.AreEqual(400, actionResult?.StatusCode);
	}

	[TestMethod]
	[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)] // fake storage uses unix paths
	[DataRow("/other", "/sub/a.jpg", false)] // own folder is removed
	[DataRow("/sub", "/sub/a.jpg", true)] // the temp folder itself is kept
	[DataRow("/other", "/", true)] // no parent folder
	public void DeleteParentFolder_OnlyRemovesFolderBesideTempFolder(string tempFolder,
		string tempPath, bool folderStays)
	{
		var storage = new FakeIStorage(["/", "/sub"]);
		var settings = new AppSettings { TempFolder = tempFolder };
		var controller = new UploadController(_import, settings,
			new FakeSelectorStorage(storage), _query,
			new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService());

		controller.DeleteParentFolder(tempPath);

		Assert.AreEqual(folderStays, storage.ExistFolder("/sub"));
	}
}
