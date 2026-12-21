using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.demo.Services;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.http.Interfaces;
using starsky.foundation.http.Services;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.realtime.Interfaces;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.sync.SyncInterfaces;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.demo.Services;

[TestClass]
[DoNotParallelize]
public class CleanDemoDataServiceTest
{
	private static readonly string[] DefaultOnly = ["default"];
	private static readonly string[] DefaultAndAcme = ["default", "acme"];

	private readonly AppSettings _appSettings;
	private readonly FakeIWebSocketConnectionsService? _fakeIWebSocketConnectionsService;
	private readonly FakeIHttpProvider? _fakeProvider;
	private readonly FakeIWebLogger? _logger;
	private readonly IServiceScopeFactory _serviceScopeFactory;
	private readonly IStorage? _storage;

	public CleanDemoDataServiceTest()
	{
		var services = new ServiceCollection();
		services.AddSingleton<AppSettings>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<ISelectorStorage, FakeSelectorStorage>();
		services.AddSingleton<ISynchronize, FakeISynchronize>();
		services.AddSingleton<IHttpClientHelper, HttpClientHelper>();
		services.AddSingleton<IHttpProvider, FakeIHttpProvider>();
		services.AddSingleton<IWebSocketConnectionsService, FakeIWebSocketConnectionsService>();
		services.AddSingleton<INotificationQuery, FakeINotificationQuery>();
		services.AddSingleton<ITenantSettings>(provider =>
			new TenantSettings(TenantIdHelper.DefaultTenantId,
				provider.GetRequiredService<AppSettings>()));

		var serviceProvider = services.BuildServiceProvider();
		_serviceScopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
		_appSettings = serviceProvider.GetRequiredService<AppSettings>();
		_fakeProvider = serviceProvider.GetRequiredService<IHttpProvider>() as FakeIHttpProvider;
		_fakeIWebSocketConnectionsService =
			serviceProvider.GetRequiredService<IWebSocketConnectionsService>() as
				FakeIWebSocketConnectionsService;
		_logger = serviceProvider.GetRequiredService<IWebLogger>() as FakeIWebLogger;
		_storage =
			serviceProvider.GetRequiredService<ISelectorStorage>()
				.Get(SelectorStorage.StorageServices.SubPath) as FakeIStorage;
	}

	[TestMethod]
	[Timeout(1000, CooperativeCancellation = true)]
	public void CleanDemoDataService_ExecuteAsync_StartAsync_Test()
	{
		Environment.SetEnvironmentVariable("app__storageFolder", null);
		var service = new CleanDemoDataService(_serviceScopeFactory);

		var source = new CancellationTokenSource();
		var token = source.Token;
		source.Cancel(); // <- cancel before start

		var dynMethod = service.GetType().GetMethod("ExecuteAsync",
			BindingFlags.NonPublic | BindingFlags.Instance);
		if ( dynMethod == null )
		{
			throw new Exception("missing ExecuteAsync");
		}

		dynMethod.Invoke(service, [token]);

		Assert.AreEqual(0, _logger?.TrackedExceptions.Count);

		source.Dispose();
	}

	[TestMethod]
	public async Task RunAsync_MissingEnvVariable()
	{
		_appSettings.DemoUnsafeDeleteStorageFolder = true;
		Environment.SetEnvironmentVariable("app__storageFolder", null);

		var result = await new CleanDemoDataService(_serviceScopeFactory).RunAsync();
		Assert.IsNull(result);
	}

	[TestMethod]
	public async Task RunAsync_NotInDemoMode()
	{
		_appSettings.DemoUnsafeDeleteStorageFolder = false;
		Environment.SetEnvironmentVariable("app__storageFolder", "/tmp");

		var result = await new CleanDemoDataService(_serviceScopeFactory).RunAsync();
		Environment.SetEnvironmentVariable("app__storageFolder", null);

		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task RunAsync_NotInWebAppButDemo()
	{
		_appSettings.DemoUnsafeDeleteStorageFolder = true;
		_appSettings.ApplicationType = AppSettings.StarskyAppType.WebHtml;
		Environment.SetEnvironmentVariable("app__storageFolder", "/tmp");

		var result = await new CleanDemoDataService(_serviceScopeFactory).RunAsync();
		Environment.SetEnvironmentVariable("app__storageFolder", null);

		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task RunAsync_ShouldTrigger()
	{
		_appSettings.DemoUnsafeDeleteStorageFolder = true;
		_appSettings.ApplicationType = AppSettings.StarskyAppType.WebController;

		_appSettings.DemoData =
		[
			new() { Key = "https://qdraw.nl/", Value = "1" }
		];

		Environment.SetEnvironmentVariable("app__storageFolder", "/tmp");
		var result = await new CleanDemoDataService(_serviceScopeFactory).RunAsync();
		Environment.SetEnvironmentVariable("app__storageFolder", null);

		Assert.IsTrue(result);
		Assert.AreEqual(_fakeProvider?.UrlCalled.FirstOrDefault(),
			_appSettings.DemoData.FirstOrDefault()!.Key);
	}

	[TestMethod]
	public void GetDemoTenantIds_DefaultOnly_WhenNothingListed()
	{
		var ids = CleanDemoDataService.GetDemoTenantIds(new AppSettings(),
			new ServiceCollection().BuildServiceProvider(), new FakeIWebLogger());

		Assert.AreSequenceEqual(DefaultOnly, ids);
	}

	[TestMethod]
	public void GetDemoTenantIds_OnlyListedAndActiveTenants()
	{
		var logger = new FakeIWebLogger();
		var provider = new ServiceCollection()
			.AddSingleton<ITenantRegistry>(new FakeTenantRegistry("default", "acme", "other"))
			.BuildServiceProvider();
		var settings = new AppSettings
		{
			// default is always there, an unknown, a disabled and an invalid id are skipped
			DemoTenantIds = ["acme", "acme", "default", "gone", "../x"]
		};

		var ids = CleanDemoDataService.GetDemoTenantIds(settings, provider, logger);

		Assert.AreSequenceEqual(DefaultAndAcme, ids);
		Assert.AreEqual(2, logger.TrackedExceptions.Count(p =>
			p.Item2?.Contains("is not an active tenant") == true));
	}

	[TestMethod]
	public async Task RunAsync_ListedTenant_IsSeededAndTheOthersAreLeftAlone()
	{
		_appSettings.DemoUnsafeDeleteStorageFolder = true;
		_appSettings.ApplicationType = AppSettings.StarskyAppType.WebController;
		_appSettings.DemoTenantIds = ["acme"];
		_appSettings.DemoData = [new() { Key = "https://qdraw.nl/", Value = "1" }];

		var services = new ServiceCollection();
		services.AddSingleton(_appSettings);
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<ISelectorStorage, FakeSelectorStorage>();
		services.AddSingleton<ISynchronize, FakeISynchronize>();
		services.AddSingleton<IHttpClientHelper, HttpClientHelper>();
		services.AddSingleton<IHttpProvider, FakeIHttpProvider>();
		services.AddSingleton<IWebSocketConnectionsService, FakeIWebSocketConnectionsService>();
		services.AddSingleton<INotificationQuery, FakeINotificationQuery>();
		services.AddSingleton<ITenantRegistry>(new FakeTenantRegistry("default", "acme"));
		services.AddScoped<ITenantContext, TenantContext>();
		var seededTenants = new List<string>();
		services.AddScoped<ITenantSettings>(provider =>
		{
			var tenantId = provider.GetRequiredService<ITenantContext>().TenantId;
			var settings = TenantSettings.ForFolders(tenantId, _appSettings, "/storage",
				"/thumbs", $"/temp-{tenantId}");
			// the paths are normalised per platform (Windows), so the tenant is what is compared
			seededTenants.Add(tenantId);
			return settings;
		});

		Environment.SetEnvironmentVariable("app__storageFolder", "/tmp");
		TenantAmbient.Reset();
		var result = await new CleanDemoDataService(
			services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()).RunAsync();
		Environment.SetEnvironmentVariable("app__storageFolder", null);

		Assert.IsTrue(result);
		Assert.AreSequenceEqual(DefaultAndAcme, seededTenants.Distinct().ToList());
		// does not leak into the caller
		Assert.AreEqual("default", TenantAmbient.Current);
	}

	[TestMethod]
	public void GetDemoTenantIds_WithoutARegistry_ListedTenantsAreSkipped()
	{
		var logger = new FakeIWebLogger();

		var ids = CleanDemoDataService.GetDemoTenantIds(
			new AppSettings { DemoTenantIds = ["acme"] },
			new ServiceCollection().BuildServiceProvider(), logger);

		Assert.AreSequenceEqual(DefaultOnly, ids);
		Assert.HasCount(1, logger.TrackedExceptions);
	}

	private IServiceScopeFactory FailingTenantFactory(string failingTenant, FakeIWebLogger logger)
	{
		_appSettings.DemoUnsafeDeleteStorageFolder = true;
		_appSettings.ApplicationType = AppSettings.StarskyAppType.WebController;
		_appSettings.DemoTenantIds = ["acme"];
		_appSettings.DemoData = [new() { Key = "https://qdraw.nl/", Value = "1" }];

		var services = new ServiceCollection();
		services.AddSingleton(_appSettings);
		services.AddSingleton<IWebLogger>(logger);
		services.AddScoped<ISelectorStorage>(provider =>
			provider.GetRequiredService<ITenantContext>().TenantId == failingTenant
				? throw new InvalidOperationException("storage of this tenant is broken")
				: new FakeSelectorStorage());
		services.AddSingleton<ISynchronize, FakeISynchronize>();
		services.AddSingleton<IHttpClientHelper, HttpClientHelper>();
		services.AddSingleton<IHttpProvider, FakeIHttpProvider>();
		services.AddSingleton<IWebSocketConnectionsService, FakeIWebSocketConnectionsService>();
		services.AddSingleton<INotificationQuery, FakeINotificationQuery>();
		services.AddSingleton<ITenantRegistry>(new FakeTenantRegistry("default", "acme"));
		services.AddScoped<ITenantContext, TenantContext>();
		services.AddScoped<ITenantSettings>(provider =>
			TenantSettings.ForFolders(provider.GetRequiredService<ITenantContext>().TenantId,
				_appSettings, "/storage", "/thumbs", "/temp"));
		return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
	}

	[TestMethod]
	public async Task RunAsync_DefaultTenantFails_TheExceptionIsNotHidden()
	{
		var factory = FailingTenantFactory("default", new FakeIWebLogger());

		Environment.SetEnvironmentVariable("app__storageFolder", "/tmp");
		try
		{
			await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
				await new CleanDemoDataService(factory).RunAsync());
		}
		finally
		{
			Environment.SetEnvironmentVariable("app__storageFolder", null);
		}
	}

	[TestMethod]
	public async Task RunAsync_OtherTenantFails_IsLoggedAndTheDemoContinues()
	{
		var logger = new FakeIWebLogger();
		var factory = FailingTenantFactory("acme", logger);

		Environment.SetEnvironmentVariable("app__storageFolder", "/tmp");
		bool? result;
		try
		{
			result = await new CleanDemoDataService(factory).RunAsync();
		}
		finally
		{
			Environment.SetEnvironmentVariable("app__storageFolder", null);
		}

		Assert.IsTrue(result);
		Assert.Contains(p => p.Item2?.Contains("failed for tenant acme") == true,
			logger.TrackedExceptions);
	}

	[TestMethod]
	public void CleanData_Ignore()
	{
		var storage = new FakeIStorage(["/", "/.stfolder"]);
		CleanDemoDataService.CleanData(storage, new FakeIWebLogger());

		Assert.IsTrue(storage.ExistFolder("/.stfolder"));
	}

	[TestMethod]
	public void CleanData_Remove_Folder()
	{
		var storage = new FakeIStorage(["/", "/test"]);
		CleanDemoDataService.CleanData(storage, new FakeIWebLogger());

		Assert.IsFalse(storage.ExistFolder("/test"));
	}

	[TestMethod]
	public void CleanData_Remove_File()
	{
		var storage = new FakeIStorage(["/", "/test", "/t2"],
			["/test.jpg"]);

		CleanDemoDataService.CleanData(storage, new FakeIWebLogger());

		Assert.IsFalse(storage.ExistFile("/test.jpg"));
	}

	[TestMethod]
	public void CleanData_Remove_File_KeepGitIgnore()
	{
		var storage = new FakeIStorage(["/", "/test", "/t2"],
			["/.gitignore", "/.gitkeep"]);

		CleanDemoDataService.CleanData(storage, new FakeIWebLogger());

		Assert.IsTrue(storage.ExistFile("/.gitignore"));
		Assert.IsTrue(storage.ExistFile("/.gitkeep"));
	}

	[TestMethod]
	public void CleanData_Remove_Nothing()
	{
		var storage = new FakeIStorage();

		CleanDemoDataService.CleanData(storage, new FakeIWebLogger());

		Assert.IsFalse(storage.ExistFile("/test.jpg"));
	}

	[TestMethod]
	public async Task PushToSockets_Nothing()
	{
		var updatedList = new List<FileIndexItem>();
		var result =
			await new CleanDemoDataService(_serviceScopeFactory).PushToSockets(updatedList);

		Assert.IsFalse(result);
	}


	[TestMethod]
	public async Task PushToSockets_PushData()
	{
		if ( _fakeIWebSocketConnectionsService == null )
		{
			throw new WebException("_fakeIWebSocketConnectionsService is null");
		}

		_fakeIWebSocketConnectionsService.FakeSendToAllAsync =
			[];
		var updatedList = new List<FileIndexItem>
		{
			new("/test.jpg") { Status = FileIndexItem.ExifStatus.Ok }
		};
		var result =
			await new CleanDemoDataService(_serviceScopeFactory).PushToSockets(updatedList);

		Assert.IsTrue(result);

		Assert.HasCount(1, _fakeIWebSocketConnectionsService.FakeSendToAllAsync);
		Assert.Contains("/test.jpg", _fakeIWebSocketConnectionsService.FakeSendToAllAsync.First());
	}

	[TestMethod]
	public async Task DownloadAsync_AppSettingsMissing()
	{
		if ( _logger == null )
		{
			throw new WebException("logger is null");
		}

		var appSettings = new AppSettings();
		var fakeIHttpClientHelper =
			new FakeIHttpProvider(new Dictionary<string, HttpContent>());
		var httpClientHelper =
			new HttpClientHelper(fakeIHttpClientHelper, _serviceScopeFactory, _logger);
		var storage = new FakeIStorage();

		var result = await CleanDemoDataService.DownloadAsync(appSettings,
			httpClientHelper, storage, storage, _logger);
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task DownloadAsync_IsDownloading()
	{
		if ( _logger == null || _storage == null )
		{
			throw new WebException("logger or storage is null");
		}

		var appSettings = new AppSettings
		{
			DemoData =
			[
				new() { Key = "https://qdraw.nl/_settings.json", Value = "1" }
			]
		};

		var content = "{" +
					  "\"Copy\": {" +
					  "\"1000/20211117_091926_dsc00514_e_kl1k.jpg\": true" +
					  "}" +
					  "}";
		var fakeIHttpClientHelper = new FakeIHttpProvider(new Dictionary<string, HttpContent>
		{
			{ "https://qdraw.nl/_settings.json", new StringContent(content) },
			{
				"https://qdraw.nl/1000/20211117_091926_dsc00514_e_kl1k.jpg",
				new StringContent("test")
			}
		});

		var httpClientHelper =
			new HttpClientHelper(fakeIHttpClientHelper, _serviceScopeFactory, _logger);

		var result = await CleanDemoDataService.DownloadAsync(appSettings,
			httpClientHelper, _storage, _storage, _logger);

		Assert.IsTrue(result);

		var c1 = fakeIHttpClientHelper.UrlCalled.Count(p => p == "https://qdraw.nl/_settings.json");
		Assert.AreEqual(1, c1);

		var c1A = fakeIHttpClientHelper.UrlCalled.Count(p =>
			p == "https://qdraw.nl/1000/20211117_091926_dsc00514_e_kl1k.jpg");
		Assert.AreEqual(1, c1A);
	}

	[TestMethod]
	public async Task DownloadAsync_IsDownloading_InvalidData()
	{
		if ( _logger == null || _storage == null )
		{
			throw new WebException("logger or storage is null");
		}

		var appSettings = new AppSettings
		{
			DemoData =
			[
				new() { Key = "https://qdraw.nl/_settings.json", Value = "1" }
			]
		};

		var content = "{{{";
		var fakeIHttpClientHelper = new FakeIHttpProvider(new Dictionary<string, HttpContent>
		{
			{ "https://qdraw.nl/_settings.json", new StringContent(content) },
			{
				"https://qdraw.nl/1000/20211117_091926_dsc00514_e_kl1k.jpg",
				new StringContent("test")
			}
		});

		var httpClientHelper =
			new HttpClientHelper(fakeIHttpClientHelper, _serviceScopeFactory, _logger);

		var result = await CleanDemoDataService.DownloadAsync(appSettings,
			httpClientHelper, _storage, _storage, _logger);

		Assert.IsTrue(result);

		var c1 = fakeIHttpClientHelper.UrlCalled.Count(p => p == "https://qdraw.nl/_settings.json");
		Assert.AreEqual(1, c1);

		var c1A = fakeIHttpClientHelper.UrlCalled.Count(p =>
			p == "https://qdraw.nl/1000/20211117_091926_dsc00514_e_kl1k.jpg");
		Assert.AreEqual(0, c1A);
	}

	[TestMethod]
	public void Deserialize_ParsingFail()
	{
		var result = CleanDemoDataService.Deserialize(
			string.Empty, new FakeIWebLogger(), new FakeIStorage(), string.Empty);

		Assert.IsNull(result);
	}

	[TestMethod]
	public void Deserialize_Success()
	{
		var input = "{" +
					"\"Copy\": {" +
					"\"1000/20211117_091926_dsc00514_e_kl1k.jpg\": true" +
					"}" +
					"}";
		var result = CleanDemoDataService.Deserialize(input,
			new FakeIWebLogger(), new FakeIStorage(), string.Empty);

		Assert.AreEqual("1000/20211117_091926_dsc00514_e_kl1k.jpg",
			result!.Copy.FirstOrDefault().Key);
	}
}
