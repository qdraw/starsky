using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Extensions;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.worker.Backends;
using starsky.foundation.worker.CpuEventListener.Interfaces;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Metrics;
using starsky.foundation.worker.Models;
using starsky.foundation.worker.ThumbnailServices;
using starsky.foundation.worker.ThumbnailServices.Exceptions;
using starsky.foundation.worker.ThumbnailServices.Interfaces;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.worker.ThumbnailServices;

/// <summary>
///     ThumbnailBackgroundTaskQueueTest
/// </summary>
[TestClass]
public sealed class ThumbnailQueuedHostedServiceTest
{
	private const string TestJobType = "Test.ThumbnailQueue.v1";
	private readonly IThumbnailQueuedHostedService _bgTaskQueue;
	private readonly IServiceScopeFactory _scopeFactory;

	public ThumbnailQueuedHostedServiceTest()
	{
		// Start using dependency injection
		var builder = new ConfigurationBuilder();
		var dict = new Dictionary<string, string?> { { "App:Verbose", "true" } };
		// Add random config to dependency injection
		builder.AddInMemoryCollection(dict);
		// build config
		var configuration = builder.Build();
		var services = new ServiceCollection();

		// inject config as object to a service
		services.ConfigurePoCo<AppSettings>(configuration.GetSection("App"));

		// Add Background services
		services.AddSingleton<IHostedService, ThumbnailQueuedHostedService>();
		services.AddSingleton<IThumbnailQueuedHostedService, ThumbnailBackgroundTaskQueue>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<ICpuUsageListener, FakeICpuUsageListener>();
		// metrics
		services.AddSingleton<IMeterFactory, FakeIMeterFactory>();
		services.AddSingleton<ThumbnailBackgroundQueuedMetrics>();
		services.AddScoped<IBackgroundJobHandler, TestThumbnailBackgroundJobHandler>();

		// build the service
		var serviceProvider = services.BuildServiceProvider();
		_bgTaskQueue = serviceProvider.GetRequiredService<IThumbnailQueuedHostedService>();
		_scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
	}

	public TestContext TestContext { get; set; }

	private static BackgroundTaskQueueJob CreateJob(string payload = "ok")
	{
		return new BackgroundTaskQueueJob
		{
			JobType = TestJobType,
			PayloadJson = payload,
			MetaData = string.Empty
		};
	}

	[TestMethod]
	public async Task ThumbnailQueuedHostedServiceTest_DequeueAsync()
	{
		await _bgTaskQueue.QueueJobAsync(CreateJob());
		Assert.AreEqual(1, _bgTaskQueue.Count());
	}

	[TestMethod]
	public async Task Count_AddOneForCount()
	{
		var backgroundQueue = new ThumbnailBackgroundTaskQueue(new FakeICpuUsageListener(),
			new FakeIWebLogger(), new AppSettings(), _scopeFactory);
		await backgroundQueue.QueueJobAsync(CreateJob());

		var count = backgroundQueue.Count();
		Assert.AreEqual(1, count);
	}

	[TestMethod]
	public async Task Constructor_WithFactory_UsesQueueNameConstant()
	{
		var factory = new RecordingThumbnailQueueBackendFactory();
		var queue = new ThumbnailBackgroundTaskQueue(new FakeICpuUsageListener(),
			new FakeIWebLogger(), new AppSettings(), _scopeFactory, factory);

		await queue.QueueJobAsync(CreateJob());

		Assert.AreEqual(QueueNames.Thumbnail, factory.LastQueueName);
	}

	[TestMethod]
	public async Task Count_AddOneForCount_UsageException()
	{
		// Arrange
		var e = new FakeICpuUsageListener(100d);
		Console.WriteLine(e.CpuUsageMean);

		var backgroundQueue = new ThumbnailBackgroundTaskQueue(e, new FakeIWebLogger(),
			new AppSettings(), _scopeFactory);

		// Act & Assert
		await Assert.ThrowsExactlyAsync<ToManyUsageException>(async () => await Test());

		return;

		async Task Test()
		{
			await backgroundQueue.QueueJobAsync(CreateJob());
			var count = backgroundQueue.Count();
			Assert.AreEqual(0, count);
		}
	}

	/// <summary>
	///     @see: https://stackoverflow.com/a/51224556
	/// </summary>
	/// <exception cref="NotSupportedException">not found</exception>
	/// <exception cref="NullReferenceException">null ref</exception>
	[TestMethod]
	[Timeout(5000, CooperativeCancellation = true)]
	[SuppressMessage("Usage", "S2589:Dup isExecuted")]
	public async Task ThumbnailQueuedHostedServiceTest_Verify_Hosted_Service_Executes_Task()
	{
		IServiceCollection services = new ServiceCollection();
		services.AddSingleton<IHostedService, ThumbnailQueuedHostedService>();
		services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
		services.AddSingleton<IThumbnailQueuedHostedService, ThumbnailBackgroundTaskQueue>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<ICpuUsageListener, FakeICpuUsageListener>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<AppSettings, AppSettings>();
		services.AddSingleton<IMeterFactory, FakeIMeterFactory>();
		services.AddSingleton<ThumbnailBackgroundQueuedMetrics>();
		services.AddScoped<IBackgroundJobHandler, TestThumbnailBackgroundJobHandler>();

		var serviceProvider = services.BuildServiceProvider();
		var hostedServices = serviceProvider.GetServices<IHostedService>().ToList();
		if ( hostedServices.Count != 1 )
		{
			throw new NotSupportedException("hostedServices.Count() != 1");
		}

		var service = hostedServices[0] as ThumbnailQueuedHostedService;
		var backgroundQueue = serviceProvider.GetService<IThumbnailQueuedHostedService>();
		if ( service == null )
		{
			throw new NullReferenceException("bg is null");
		}

		await service.StartAsync(CancellationToken.None);
		TestThumbnailBackgroundJobHandler.ExecutedCount = 0;
		await backgroundQueue!.QueueJobAsync(CreateJob());

		await Task.Delay(100, TestContext.CancellationTokenSource.Token);
		if ( TestThumbnailBackgroundJobHandler.ExecutedCount == 0 )
		{
			await Task.Delay(400, TestContext.CancellationTokenSource.Token);
		}

		if ( TestThumbnailBackgroundJobHandler.ExecutedCount == 0 )
		{
			await Task.Delay(500, TestContext.CancellationTokenSource.Token);
		}

		Assert.IsGreaterThan(0, TestThumbnailBackgroundJobHandler.ExecutedCount);
		await service.StopAsync(CancellationToken.None);
	}

	[TestMethod]
	public void ThrowExceptionIfCpuUsageIsToHigh_ShouldThrowException_WhenCpuUsageIsHigh()
	{
		// Arrange
		var cpuUsageListenerService = new FakeICpuUsageListener(90);

		var logger = new FakeIWebLogger();
		var appSettings =
			new AppSettings { CpuUsageMaxPercentage = 80 }; // Set max CPU usage threshold

		var queue = new ThumbnailBackgroundTaskQueue(cpuUsageListenerService, logger, appSettings,
			_scopeFactory);

		// Act & Assert
		Assert.ThrowsExactly<ToManyUsageException>(() =>
			queue.ThrowExceptionIfCpuUsageIsToHigh("TestMetaData"));
	}

	[TestMethod]
	public void ThrowExceptionIfCpuUsageIsToHigh_SkipIfToLow()
	{
		// Arrange
		var cpuUsageListenerService = new FakeICpuUsageListener(2);

		var logger = new FakeIWebLogger();
		var appSettings =
			new AppSettings { CpuUsageMaxPercentage = 80 }; // Set max CPU usage threshold

		var queue = new ThumbnailBackgroundTaskQueue(cpuUsageListenerService, logger, appSettings,
			_scopeFactory);

		// Act & Assert
		Assert.IsTrue(queue.ThrowExceptionIfCpuUsageIsToHigh("TestMetaData"));
	}

	[TestMethod]
	public async Task ThumbnailQueuedHostedServiceTest_ArgumentNullExceptionFail()
	{
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () =>
		{
			await _bgTaskQueue.QueueJobAsync(null!);
		});
	}

	[TestMethod]
	public async Task ThumbnailQueuedHostedServiceTest_JobTypeRequired_ArgumentException()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(async () =>
		{
			await _bgTaskQueue.QueueJobAsync(new BackgroundTaskQueueJob());
		});
	}

	[TestMethod]
	[Timeout(5000, CooperativeCancellation = true)]
	[SuppressMessage("Usage", "S2589:Dup isExecuted")]
	public async Task BackgroundQueuedHostedServiceTestHandleException()
	{
		IServiceCollection services = new ServiceCollection();
		services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
		services.AddSingleton<IHostedService, ThumbnailQueuedHostedService>();
		services.AddSingleton<IThumbnailQueuedHostedService, ThumbnailBackgroundTaskQueue>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddSingleton<AppSettings, AppSettings>();
		services.AddSingleton<ICpuUsageListener, FakeICpuUsageListener>();
		services.AddSingleton<IMeterFactory, FakeIMeterFactory>();
		services.AddSingleton<ThumbnailBackgroundQueuedMetrics>();
		services.AddScoped<IBackgroundJobHandler, TestThumbnailBackgroundJobHandler>();

		var serviceProvider = services.BuildServiceProvider();
		var hostedServices = serviceProvider.GetServices<IHostedService>().ToList();
		if ( hostedServices.Count != 1 )
		{
			throw new NotSupportedException("hostedServices.Count() != 1");
		}

		var service = hostedServices[0] as ThumbnailQueuedHostedService;
		var backgroundQueue = serviceProvider.GetService<IThumbnailQueuedHostedService>();
		await service!.StartAsync(CancellationToken.None);

		TestThumbnailBackgroundJobHandler.ExecutedCount = 0;
		await backgroundQueue!.QueueJobAsync(CreateJob("throw"));

		await Task.Delay(100, TestContext.CancellationTokenSource.Token);
		if ( TestThumbnailBackgroundJobHandler.ExecutedCount == 0 )
		{
			await Task.Delay(400, TestContext.CancellationTokenSource.Token);
		}

		if ( TestThumbnailBackgroundJobHandler.ExecutedCount == 0 )
		{
			await Task.Delay(500, TestContext.CancellationTokenSource.Token);
		}

		Assert.IsGreaterThan(0, TestThumbnailBackgroundJobHandler.ExecutedCount);
	}

	[TestMethod]
	public void ExecuteAsync_NonWebController_DoesNotProcess()
	{
		var fakeLogger = new FakeIWebLogger();
		var scopeFactory = new ServiceCollection().BuildServiceProvider()
			.GetRequiredService<IServiceScopeFactory>();
		var service = new ThumbnailQueuedHostedService(new FakeThumbnailBackgroundTaskQueue(),
			fakeLogger,
			new AppSettings { ApplicationType = AppSettings.StarskyAppType.MountWatcher },
			scopeFactory);

		var method = service.GetType().GetTypeInfo().GetDeclaredMethod("ExecuteAsync");
		Assert.IsNotNull(method);
		method.Invoke(service, [CancellationToken.None]);

		Assert.DoesNotContain(
			p => p.Item2?.Contains("Queued Hosted Service for Thumbnails") == true,
			fakeLogger.TrackedInformation);
	}

	[TestMethod]
	[Timeout(5000, CooperativeCancellation = true)]
	public async Task StartAsync_CancelBeforeStart()
	{
		var fakeLogger = new FakeIWebLogger();
		var scopeFactory = new ServiceCollection().BuildServiceProvider()
			.GetRequiredService<IServiceScopeFactory>();
		var service = new ThumbnailQueuedHostedService(new FakeThumbnailBackgroundTaskQueue(),
			fakeLogger, new AppSettings(), scopeFactory);

		using var cancelTokenSource = new CancellationTokenSource();
		await cancelTokenSource.CancelAsync();

		// use reflection to hit protected method
		var method = service.GetType().GetTypeInfo().GetDeclaredMethod("ExecuteAsync");
		Assert.IsNotNull(method);
		method.Invoke(service, [cancelTokenSource.Token]);
		// should stop and not hit timeout
	}

	[TestMethod]
	[Timeout(2000, CooperativeCancellation = true)]
	public async Task ThumbnailQueuedHostedService_Update_End_StopAsync_Test()
	{
		var logger = new FakeIWebLogger();
		var scopeFactory = new ServiceCollection().BuildServiceProvider()
			.GetRequiredService<IServiceScopeFactory>();
		var service = new ThumbnailQueuedHostedService(new FakeThumbnailBackgroundTaskQueue(),
			logger, new AppSettings(), scopeFactory);

		using var source = new CancellationTokenSource();
		var token = source.Token;
		await source.CancelAsync(); // <- cancel before start

		await service.StopAsync(token);

		Assert.IsTrue(logger.TrackedInformation.LastOrDefault().Item2?.Contains("is stopping"));
	}
}

internal sealed class TestThumbnailBackgroundJobHandler : IBackgroundJobHandler
{
	public static int ExecutedCount { get; set; }
	public string JobType => "Test.ThumbnailQueue.v1";

	public Task ExecuteAsync(string? payloadJson, CancellationToken cancellationToken)
	{
		ExecutedCount++;
		if ( payloadJson == "throw" )
		{
			throw new Exception();
		}

		return Task.CompletedTask;
	}
}

internal sealed class RecordingThumbnailQueueBackendFactory : IQueueBackendFactory
{
	private readonly InMemoryQueueBackend _backend = new();
	public string? LastQueueName { get; private set; }

	public IBaseBackgroundTaskQueue Create(string queueName)
	{
		LastQueueName = queueName;
		return _backend;
	}
}
