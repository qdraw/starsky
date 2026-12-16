using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using starsky.feature.demo.Models;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.http.Interfaces;
using starsky.foundation.injection;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.realtime.Interfaces;
using starsky.foundation.storage.Helpers;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Storage;
using starsky.foundation.sync.SyncInterfaces;

[assembly: InternalsVisibleTo("starskytest")]

namespace starsky.feature.demo.Services;

[Service(typeof(IHostedService), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class CleanDemoDataService(IServiceScopeFactory serviceScopeFactory)
	: BackgroundService
{
	private const string DemoFolderName = "demo";

	/// <summary>
	///     Running scoped services
	/// </summary>
	/// <param name="stoppingToken">Cancellation Token, but it ignored</param>
	/// <returns>CompletedTask</returns>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		await RunAsync();
	}

	public async Task<bool?> RunAsync()
	{
		using var scope = serviceScopeFactory.CreateScope();
		var appSettings = scope.ServiceProvider.GetRequiredService<AppSettings>();
		var logger = scope.ServiceProvider.GetRequiredService<IWebLogger>();

		if ( appSettings.DemoUnsafeDeleteStorageFolder != true || appSettings.ApplicationType !=
			AppSettings.StarskyAppType.WebController )
		{
			return false;
		}

		if ( Environment.GetEnvironmentVariable("app__storageFolder") == null )
		{
			logger.LogError("[demo mode on] Environment variable app__storageFolder is not set");
			return null;
		}

		var tenantIds = GetDemoTenantIds(appSettings, scope.ServiceProvider, logger);
		var failures = await TenantJobs.ForTenantsAsync(serviceScopeFactory, tenantIds,
			(serviceProvider, tenantId) =>
				SeedTenantAsync(serviceProvider, appSettings, tenantId),
			(tenantId, exception) =>
				logger.LogError($"[demo mode on] failed for tenant {tenantId}: " +
				                exception.Message, exception));

		// the default tenant is the demo itself: a failure there is not hidden
		var defaultFailure = failures.Find(p => p.TenantId == TenantIdHelper.DefaultTenantId);
		if ( defaultFailure != null )
		{
			ExceptionDispatchInfo.Capture(defaultFailure.Exception).Throw();
		}

		return true;
	}

	/// <summary>
	///     The default tenant always, and the other tenants only when they are listed in
	///     DemoTenantIds: the storage of a tenant is never deleted by accident
	/// </summary>
	internal static List<string> GetDemoTenantIds(AppSettings appSettings,
		IServiceProvider serviceProvider, IWebLogger logger)
	{
		var tenantIds = new List<string> { TenantIdHelper.DefaultTenantId };
		var registry = serviceProvider.GetService<ITenantRegistry>();
		foreach ( var tenantId in appSettings.DemoTenantIds.Distinct()
			         .Where(p => p != TenantIdHelper.DefaultTenantId) )
		{
			if ( !TenantIdHelper.IsValid(tenantId) || registry?.IsActive(tenantId) != true )
			{
				logger.LogError($"[demo mode on] DemoTenantIds: '{tenantId}' " +
				                "is not an active tenant, skipped");
				continue;
			}

			tenantIds.Add(tenantId);
		}

		return tenantIds;
	}

	private async Task SeedTenantAsync(IServiceProvider serviceProvider,
		AppSettings appSettings, string tenantId)
	{
		var logger = serviceProvider.GetRequiredService<IWebLogger>();
		var selectorStorage = serviceProvider.GetRequiredService<ISelectorStorage>();
		var sync = serviceProvider.GetRequiredService<ISynchronize>();
		var subStorage = selectorStorage.Get(SelectorStorage.StorageServices.SubPath);
		var hostStorage = selectorStorage.Get(SelectorStorage.StorageServices.HostFilesystem);
		var httpClientHelper = serviceProvider.GetRequiredService<IHttpClientHelper>();
		var tenantSettings = serviceProvider.GetRequiredService<ITenantSettings>();

		logger.LogInformation($"[demo mode on] tenant {tenantId}");
		CleanData(subStorage, logger);
		await DownloadAsync(appSettings, httpClientHelper, hostStorage, subStorage, logger,
			tenantSettings.TempFolder);
		await sync.Sync("/", PushToSockets);
	}

	internal static void CleanData(IStorage subStorage, IWebLogger logger)
	{
		if ( subStorage.ExistFolder("/.stfolder") )
		{
			logger.LogError("stfolder exists so exit");
			return;
		}

		// parent directories
		var directories = subStorage.GetDirectories("/");
		foreach ( var directory in directories )
		{
			subStorage.FolderDelete(directory);
		}

		// clean files in root
		var getAllFiles = subStorage.GetAllFilesInDirectory("/")
			.Where(p => p != "/.gitkeep" && p != "/.gitignore").ToList();
		foreach ( var filePath in getAllFiles )
		{
			subStorage.FileDelete(filePath);
		}
	}

	internal async Task<bool> PushToSockets(List<FileIndexItem> updatedList)
	{
		var filtered = updatedList.Where(p => p.FilePath != "/").ToList();
		if ( filtered.Count == 0 )
		{
			return false;
		}

		// the notification is for the tenant that is being seeded
		using var scope = serviceScopeFactory.CreateTenantScope(TenantAmbient.Current);
		var connectionsService =
			scope.ServiceProvider.GetRequiredService<IWebSocketConnectionsService>();
		var notificationQuery = scope.ServiceProvider.GetRequiredService<INotificationQuery>();

		var webSocketResponse =
			new ApiNotificationResponseModel<List<FileIndexItem>>(filtered,
				ApiNotificationType.CleanDemoData);
		await connectionsService.SendToAllAsync(webSocketResponse, CancellationToken.None);
		await notificationQuery.AddNotification(webSocketResponse);
		return true;
	}

	internal static PublishManifestDemo? Deserialize(string result, IWebLogger webLogger,
		IStorage hostStorage, string settingsJsonFullPath)
	{
		PublishManifestDemo? data = null;
		try
		{
			data = JsonSerializer.Deserialize<PublishManifestDemo?>(result);
		}
		catch ( JsonException exception )
		{
			webLogger.LogError("[Deserialize] catch-ed", exception);
			// and delete to retry
			hostStorage.FileDelete(settingsJsonFullPath);
		}

		return data;
	}

	internal static async Task<bool> DownloadAsync(AppSettings appSettings,
		IHttpClientHelper httpClientHelper, IStorage hostStorage,
		IStorage subStorage, IWebLogger webLogger, string? tempFolder = null)
	{
		if ( appSettings.DemoData.Count == 0 )
		{
			webLogger.LogError("DemoData is empty");
			return false;
		}

		webLogger.LogInformation("Download demo data");

		var cacheFolder = Path.Combine(tempFolder ?? appSettings.TempFolder, DemoFolderName);
		hostStorage.CreateDirectory(cacheFolder);

		foreach ( var (jsonUrl, dir) in appSettings.DemoData )
		{
			hostStorage.CreateDirectory(Path.Combine(cacheFolder, dir));

			var settingsJsonFullPath =
				Path.Combine(cacheFolder, dir, "_settings.json");
			if ( !hostStorage.ExistFile(settingsJsonFullPath) &&
				 !await httpClientHelper.Download(jsonUrl, settingsJsonFullPath) )
			{
				webLogger.LogInformation("Skip due not exists: " + settingsJsonFullPath);
				continue;
			}

			var result = await StreamToStringHelper.StreamToStringAsync(
				hostStorage.ReadStream(settingsJsonFullPath));

			var data = Deserialize(result, webLogger, hostStorage, settingsJsonFullPath);
			if ( data == null )
			{
				webLogger.LogError("[DownloadAsync] data is null");
				continue;
			}

			var baseUrl = jsonUrl.Replace("_settings.json", string.Empty); // ends with slash

			foreach ( var keyValuePairKey in data.Copy.Where(p => p.Value
						 && p.Key.Contains("1000")).Select(p => p.Key) )
			{
				var regex = new Regex("\\?.+$",
					RegexOptions.None, TimeSpan.FromMilliseconds(100));
				var fileName =
					FilenamesHelper.GetFileName(regex.Replace(keyValuePairKey, string.Empty));
				var cacheFilePath = Path.Combine(cacheFolder, dir, fileName);

				if ( !hostStorage.ExistFile(cacheFilePath) )
				{
					await httpClientHelper.Download(baseUrl + keyValuePairKey, cacheFilePath);
				}

				subStorage.CreateDirectory(dir);

				await subStorage.WriteStreamAsync(
					hostStorage.ReadStream(cacheFilePath),
					PathHelper.AddSlash(dir) + fileName);
			}
		}

		webLogger.LogInformation("Demo data seed done");
		return true;
	}
}
