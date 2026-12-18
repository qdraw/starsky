using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.Controllers;
using starsky.feature.export.Interfaces;
using starsky.feature.export.Services;
using starsky.foundation.database.Data;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.database.Query;
using starsky.foundation.platform.Extensions;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.readmeta.Interfaces;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Models;
using starsky.foundation.storage.Storage;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Interfaces;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Metrics;
using starsky.foundation.worker.Services;
using starsky.foundation.writemeta.Interfaces;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;
using starsky.foundation.platform.Tenancy;

namespace starskytest.Controllers;

[TestClass]
public sealed class ExportControllerTest
{
	private readonly AppSettings _appSettings;
	private readonly IUpdateBackgroundTaskQueue _bgTaskQueue;
	private readonly CreateAnImage _createAnImage;
	private readonly Query _query;
	private readonly ServiceProvider _serviceProvider;

	public ExportControllerTest()
	{
		var provider = new ServiceCollection()
			.AddMemoryCache()
			.BuildServiceProvider();
		var memoryCache = provider.GetService<IMemoryCache>();

		var builderDb = new DbContextOptionsBuilder<ApplicationDbContext>();
		builderDb.UseInMemoryDatabase(nameof(ExportControllerTest));
		var options = builderDb.Options;
		var context = new ApplicationDbContext(options);
		_query = new Query(context, new AppSettings(), null!,
			new FakeIWebLogger(), memoryCache);

		// Inject Fake Exiftool; dependency injection
		var services = new ServiceCollection();
		services.AddSingleton<IExifTool, FakeExifTool>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();

		// Fake the readMeta output
		services.AddSingleton<IReadMeta, FakeReadMeta>();

		// Inject Config helper
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		// random config
		_createAnImage = new CreateAnImage();
		var dict = new Dictionary<string, string?>
		{
			{ "App:StorageFolder", _createAnImage.BasePath },
			{ "App:ThumbnailTempFolder", _createAnImage.BasePath },
			{ "App:Verbose", "true" }
		};
		// Start using dependency injection
		var builder = new ConfigurationBuilder();
		// Add random config to dependency injection
		builder.AddInMemoryCollection(dict);
		// build config
		var configuration = builder.Build();
		// inject config as object to a service
		services.ConfigurePoCo<AppSettings>(configuration.GetSection("App"));
		services.AddSingleton<ITenantSettings>(sp => new TenantSettings(TenantIdHelper.DefaultTenantId,
			sp.GetRequiredService<AppSettings>()));

		// Add Background services
		services.AddSingleton<IHostedService, UpdateBackgroundQueuedHostedService>();
		services.AddSingleton<IUpdateBackgroundTaskQueue, UpdateBackgroundTaskQueue>();
		services.AddSingleton<IMeterFactory, FakeIMeterFactory>();
		services.AddSingleton<UpdateBackgroundQueuedMetrics>();

		services.AddSingleton<ISelectorStorage, SelectorStorage>();
		services.AddSingleton<IStorage, StorageSubPathFilesystem>();
		services.AddSingleton<IStorage, StorageHostFullPathFilesystem>();
		services.AddSingleton<IStorage, StorageThumbnailFilesystem>();

		// build the service
		_serviceProvider = services.BuildServiceProvider();
		// get the service
		_appSettings = _serviceProvider.GetRequiredService<AppSettings>();
		var scopeFactory = _serviceProvider.GetRequiredService<IServiceScopeFactory>();

		_bgTaskQueue = new UpdateBackgroundTaskQueue(scopeFactory);
	}

	public TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ExportController_CreateZipNotFound()
	{
		var iStorage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var storageSelector = new FakeSelectorStorage(iStorage);
		var export = new ExportService(_query, _appSettings, storageSelector,
			new FakeIWebLogger(), new FakeIThumbnailService(storageSelector), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));
		var controller = new ExportController(_bgTaskQueue, storageSelector, export);
		controller.ControllerContext.HttpContext = new DefaultHttpContext();

		var result = await controller.CreateZip("/fail") as NotFoundObjectResult;
		Assert.AreEqual(404, result?.StatusCode);
	}

	[TestMethod]
	public async Task CreateZip_BadRequest()
	{
		var iStorage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var storageSelector = new FakeSelectorStorage(iStorage);
		var export = new ExportService(_query, _appSettings, storageSelector,
			new FakeIWebLogger(), new FakeIThumbnailService(storageSelector), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));
		var controller = new ExportController(_bgTaskQueue, storageSelector, export);
		controller.ControllerContext.HttpContext = new DefaultHttpContext();
		controller.ModelState.AddModelError("Key", "ErrorMessage");

		var result = await controller.CreateZip(null!);

		// Assert
		Assert.IsInstanceOfType<BadRequestObjectResult>(result);
	}

	[TestMethod]
	public async Task ExportController_TestZipping()
	{
		// to avoid skip of adding zip
		var zipFilesList = Directory.GetFiles(_createAnImage.BasePath,
				"*.*", SearchOption.AllDirectories)
			.Where(p => ".zip" == Path.GetExtension(p));

		foreach ( var toDelPath in zipFilesList )
		{
			new StorageHostFullPathFilesystem(new FakeIWebLogger()).FileDelete(toDelPath);
		}

		// Setup DI with ExportBackgroundJobHandler so it can be executed
		var services = new ServiceCollection();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<IMeterFactory, FakeIMeterFactory>();

		// Register the export handler so fake queue can execute it
		services.AddScoped<IBackgroundJobHandler, ExportBackgroundJobHandler>();
		services.AddScoped<IQuery, FakeIQuery>();
		services.AddSingleton<AppSettings>();
		services.AddScoped<ITenantSettings>(sp => new TenantSettings(TenantIdHelper.DefaultTenantId,
			sp.GetRequiredService<AppSettings>()));
		services.AddScoped<IExport, ExportService>();
		services.AddScoped<IThumbnailService, FakeIThumbnailService>();
		services.AddScoped<ISelectorStorage, SelectorStorage>();
		services.AddScoped<IStorage, StorageHostFullPathFilesystem>();
		services.AddScoped<IStorage, StorageSubPathFilesystem>();

		var serviceProvider = services.BuildServiceProvider();

		// Use FakeIUpdateBackgroundTaskQueue which will execute handlers immediately
		var backgroundQueue = new FakeIUpdateBackgroundTaskQueue(
			serviceProvider.GetRequiredService<IServiceScopeFactory>());

		var tmpFolder = Path.Combine(_createAnImage.BasePath, "test-zip");
		Directory.CreateDirectory(tmpFolder);

		// the test
		var appSettings = serviceProvider.GetRequiredService<AppSettings>();
		appSettings.DatabaseType = AppSettings.DatabaseTypeList.InMemoryDatabase;
		appSettings.TempFolder = tmpFolder;
		appSettings.Verbose = true;
		appSettings.StorageFolder = _createAnImage.BasePath;

		var storageSelector = serviceProvider.GetRequiredService<ISelectorStorage>();

		var query = serviceProvider.GetRequiredService<IQuery>();
		await query.AddItemAsync(new FileIndexItem
		{
			FileName = _createAnImage.DbPath,
			ParentDirectory = "/",
			FileHash = "file-hash",
			ColorClass = ColorClassParser.Color.Winner // 1
		});

		var export = new ExportService(query, appSettings, storageSelector,
			new FakeIWebLogger(),
			new FakeIThumbnailService(storageSelector as FakeSelectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, appSettings));
		var controller = new ExportController(
			backgroundQueue, storageSelector, export)
		{
			ControllerContext = { HttpContext = new DefaultHttpContext() }
		};

		var actionResult = await controller.CreateZip(_createAnImage.DbPath) as JsonResult;

		Assert.IsNotNull(actionResult);
		var zipHash = actionResult.Value as string;

		Assert.IsNotNull(zipHash);
		Assert.Contains("SR", zipHash);

		await Task.Delay(150, TestContext.CancellationTokenSource.Token);

		// Get from real fs in to fake memory
		var sourceFullPath = Path.Join(appSettings.TempFolder, zipHash) + ".zip";
		var sourceFullPathDoneFile = Path.Join(appSettings.TempFolder, zipHash) + ".done";

		var actionResult2Zip = controller.Status(zipHash, true) as JsonResult;
		Assert.IsNotNull(actionResult2Zip);

		var resultValue = ( string? ) actionResult2Zip.Value;

		if ( resultValue != "OK" && resultValue != "Not Ready" )
		{
			throw new Exception(actionResult2Zip.StatusCode.ToString());
		}

		// Don't check if file exist due async

		File.Delete(sourceFullPath);
		File.Delete(sourceFullPathDoneFile);
		Directory.Delete(appSettings.TempFolder);
	}

	[TestMethod]
	public async Task ExportControllerTest__ThumbTrue_CreateListToExport()
	{
		var selectorStorage = _serviceProvider.GetRequiredService<ISelectorStorage>();

		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage as FakeSelectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));

		var item = new FileIndexItem
		{
			FileName = "testFile.jpg",
			ParentDirectory = "/",
			FileHash = _createAnImage.FileName,
			Status = FileIndexItem.ExifStatus.Ok
		};

		await _query.AddItemAsync(item);

		var fileIndexResultsList = new List<FileIndexItem> { item };

		var filePaths = await export.CreateListToExport(fileIndexResultsList, true);

		Assert.IsTrue(filePaths.FirstOrDefault()?.Contains(item.FileHash));
	}

	[TestMethod]
	public async Task ExportControllerTest_IncompleteInput()
	{
		var selectorStorage = _serviceProvider.GetRequiredService<ISelectorStorage>();

		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage as FakeSelectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));

		var item = new FileIndexItem
		{
			ParentDirectory = "/",
			FileHash = "test",
			Status = FileIndexItem.ExifStatus.NotFoundNotInIndex
		};

		await _query.AddItemAsync(item);

		var fileIndexResultsList = new List<FileIndexItem> { item };

		var filePaths = await export.CreateListToExport(fileIndexResultsList, true);

		Assert.IsEmpty(filePaths);
	}


	[TestMethod]
	public async Task ExportControllerTest_IncompleteInput2()
	{
		var selectorStorage = _serviceProvider.GetRequiredService<ISelectorStorage>();

		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage as FakeSelectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));

		var item = new FileIndexItem
		{
			ParentDirectory = "/",
			FileHash = null,
			Status = FileIndexItem.ExifStatus.Ok
		};

		await _query.AddItemAsync(item);

		var fileIndexResultsList = new List<FileIndexItem> { item };

		var filePaths = await export.CreateListToExport(fileIndexResultsList, true);

		Assert.IsEmpty(filePaths);
	}

	[TestMethod]
	public async Task ExportControllerTest__ThumbFalse_AddXmpFile_CreateListToExport()
	{
		var storage = new FakeIStorage(["/"],
		[
			_appSettings.DatabasePathToFilePath("/test.dng"),
			_appSettings.DatabasePathToFilePath("/test.xmp"),
			"/test.dng",
			"/test.xmp"
		]);

		var selectorStorage = new FakeSelectorStorage(storage);

		var fileIndexResultsList = new List<FileIndexItem>
		{
			new()
			{
				FileName = "test.dng",
				ParentDirectory = "/",
				FileHash = "FileHash",
				Status = FileIndexItem.ExifStatus.Ok
			}
		};
		var fakeQuery = new FakeIQuery(fileIndexResultsList);

		var export = new ExportService(fakeQuery, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));

		var filePaths = await export.CreateListToExport(fileIndexResultsList, false);

		Assert.Contains("test.dng", filePaths[0]);
		Assert.Contains("test.xmp", filePaths[1]);
	}

	[TestMethod]
	public async Task ExportControllerTest__ThumbFalse_CreateListToExport()
	{
		var selectorStorage = _serviceProvider.GetRequiredService<ISelectorStorage>();
		var hostFileSystemStorage =
			selectorStorage.Get(SelectorStorage.StorageServices
				.HostFilesystem);

		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage as FakeSelectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));

		var createAnImageNoExif = new CreateAnImageNoExif();

		var item = new FileIndexItem
		{
			FileName = createAnImageNoExif.FileName,
			ParentDirectory = "/",
			FileHash = createAnImageNoExif.FileName.Replace(".jpg", "-test"),
			Status = FileIndexItem.ExifStatus.Ok
		};

		await _query.AddItemAsync(item);

		var fileIndexResultsList = new List<FileIndexItem> { item };

		var filePaths = await export.CreateListToExport(fileIndexResultsList, false);

		Assert.IsTrue(filePaths.FirstOrDefault()?.Contains(item.FileName));

		Assert.AreEqual(FolderOrFileModel.FolderOrFileTypeList.File,
			hostFileSystemStorage.IsFolderOrFile(filePaths.FirstOrDefault()!));

		hostFileSystemStorage.FileDelete(createAnImageNoExif.FullFilePathWithDate);
	}

	[TestMethod]
	public async Task ExportControllerTest__ThumbFalse__FilePathToFileName()
	{
		var storage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var selectorStorage = new FakeSelectorStorage(storage);
		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));

		var filePaths = new List<string> { Path.Combine("test", "file.jpg") };
		var fileNames = await export.FilePathToFileNameAsync(filePaths, false);
		Assert.AreEqual("file.jpg", fileNames.FirstOrDefault());
	}

	[TestMethod]
	public async Task ExportControllerTest__ThumbTrue__FilePathToFileName()
	{
		var storage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var selectorStorage = new FakeSelectorStorage(storage);
		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));
		var filePaths = new List<string> { Path.Combine("test", "thumb.jpg") };

		await _query.AddItemAsync(new FileIndexItem
		{
			FileName = "file.jpg",
			ParentDirectory = "/test",
			FileHash = "thumb"
		});

		var fileNames = await export.FilePathToFileNameAsync(filePaths, true);
		Assert.AreEqual("file.jpg", fileNames.FirstOrDefault());

		// This is a strange one: 
		// We use thumb as base32 fileHashes but export 
		// as file.jpg or the nice original name
	}

	[TestMethod]
	public void ExportController_ZipNotFound()
	{
		var storage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var selectorStorage = new FakeSelectorStorage(storage);
		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));
		var controller = new ExportController(_bgTaskQueue, selectorStorage, export);
		controller.ControllerContext.HttpContext = new DefaultHttpContext();

		var actionResult = controller.Status("____fail", true) as NotFoundObjectResult;
		Assert.AreEqual(404, actionResult?.StatusCode);
	}

	[TestMethod]
	public void Mkdir_ReturnsBadRequest()
	{
		// Arrange
		var storage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var selectorStorage = new FakeSelectorStorage(storage);
		var export = new ExportService(_query, _appSettings, selectorStorage,
			new FakeIWebLogger(),
			new FakeIThumbnailService(selectorStorage), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));
		var controller = new ExportController(_bgTaskQueue, selectorStorage, export);
		controller.ControllerContext.HttpContext = new DefaultHttpContext();

		controller.ModelState.AddModelError("Key", "ErrorMessage");

		// Act
		var result = controller.Status(null!);

		// Assert
		Assert.IsInstanceOfType<BadRequestObjectResult>(result);
	}

	[TestMethod]
	public void Status_Returns_NotReady_When_StatusIsFalse()
	{
		// Arrange
		const string f = "TNA995920120";
		var fakeStorage = new FakeIStorage();
		var fakeExportService =
			new FakeIExport(new Dictionary<string, bool> { { f, false } });
		var httpContext = new DefaultHttpContext();
		var exportController =
			new ExportController(_bgTaskQueue, new FakeSelectorStorage(fakeStorage),
				fakeExportService)
			{ ControllerContext = { HttpContext = httpContext } };

		// Act
		var result = exportController.Status(f);

		// Assert
		Assert.IsInstanceOfType<JsonResult>(result);
		var jsonResult = ( JsonResult ) result;
		Assert.AreEqual("Not Ready", jsonResult.Value);
		Assert.AreEqual(206, httpContext.Response.StatusCode);
	}

	[TestMethod]
	public void Status_BadRequest()
	{
		var iStorage = new StorageSubPathFilesystem(_appSettings, new FakeIWebLogger());
		var storageSelector = new FakeSelectorStorage(iStorage);
		var export = new ExportService(_query, _appSettings, storageSelector,
			new FakeIWebLogger(), new FakeIThumbnailService(storageSelector), new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings));
		var controller = new ExportController(_bgTaskQueue, storageSelector, export);
		controller.ControllerContext.HttpContext = new DefaultHttpContext();
		controller.ModelState.AddModelError("Key", "ErrorMessage");

		var result = controller.Status(null!);

		// Assert
		Assert.IsInstanceOfType<BadRequestObjectResult>(result);
	}

	[TestMethod]
	public void Status_Returns_JsonResult_When_JsonIsTrue()
	{
		// Arrange
		const string f = "TNA995920129";
		const bool json = true;
		var fakeStorage = new FakeIStorage();
		var fakeExportService =
			new FakeIExport(new Dictionary<string, bool> { { f, true } });
		var exportController = new ExportController(_bgTaskQueue,
			new FakeSelectorStorage(fakeStorage), fakeExportService);
		exportController.ControllerContext.HttpContext = new DefaultHttpContext();

		// Act
		var result = exportController.Status(f, json);

		// Assert
		Assert.IsInstanceOfType<JsonResult>(result);
		var jsonResult = ( JsonResult ) result;
		Assert.AreEqual("OK", jsonResult.Value);
	}

	[TestMethod]
	public void Status_Returns_FileResult_When_JsonIsFalse()
	{
		// Arrange
		const string f = "TNA995920129";
		var fakeStorage = new FakeIStorage([],
			[f], new List<byte[]> { CreateAnImageNoExif.Bytes.ToArray() });

		var fakeExportService =
			new FakeIExport(new Dictionary<string, bool> { { f, true } });
		var exportController = new ExportController(_bgTaskQueue,
			new FakeSelectorStorage(fakeStorage), fakeExportService);
		exportController.ControllerContext.HttpContext = new DefaultHttpContext();

		// Act
		var result = exportController.Status(f);

		// Assert
		Assert.IsInstanceOfType<FileResult>(result);
		var fileResult = ( FileResult ) result;
		Assert.AreEqual("application/octet-stream", fileResult.ContentType);
	}
}
