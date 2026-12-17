using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.packagetelemetry.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Interfaces;
using starsky.Helpers;
using starskytest.FakeMocks;

namespace starskytest.Helpers;

[TestClass]
public class TimeApplicationRunningTests
{
	[TestMethod]
	public async Task SetRunningTime_ShouldCallAddOrUpdateApplicationStopping()
	{
		// Arrange
		var services = new ServiceCollection();
		var fakeDiagnosticsService = new FakeLifetimeDiagnosticsService();
		var cancellationTokenSource = new CancellationTokenSource();
		services.AddSingleton<IHostApplicationLifetime>(
			new FakeHostApplicationLifetime(cancellationTokenSource.Token));
		services.AddSingleton<ILifetimeDiagnosticsService>(fakeDiagnosticsService);
		var serviceProvider = services.BuildServiceProvider();

		var appBuilder = new FakeApplicationBuilder(serviceProvider);

		// Act
		TimeApplicationRunning.SetRunningTime(appBuilder, DateTime.UtcNow.AddMinutes(-5));

		// Simulate application stopping
		await cancellationTokenSource.CancelAsync();
		cancellationTokenSource.Dispose();

		// Assert
		var time = await fakeDiagnosticsService.GetLastApplicationStoppingTimeInMinutes();

		Console.WriteLine(time);

		Assert.IsGreaterThan(0.00000000001, time);
		Assert.IsLessThan(1000, time);
	}

	[TestMethod]
	public async Task SetRunningTime_FaultedTask_IsLoggedAndNotThrown()
	{
		var fake = new FakeLifetimeDiagnosticsService
		{
			StoppingTask = Task.FromException<DiagnosticsItem?>(
				new InvalidOperationException("connection closed"))
		};
		var logger = new FakeIWebLogger();

		await RunStopping(fake, logger);

		Assert.Contains(p => p.Item2?.Contains("Could not save") == true,
			logger.TrackedInformation);
	}

	[TestMethod]
	public async Task SetRunningTime_NeverCompletes_TimesOutAndObservesLaterFailure()
	{
		var source = new TaskCompletionSource<DiagnosticsItem?>();
		var fake = new FakeLifetimeDiagnosticsService { StoppingTask = source.Task };
		var logger = new FakeIWebLogger();

		await RunStopping(fake, logger);

		Assert.Contains(p => p.Item2?.Contains("timed out") == true,
			logger.TrackedInformation);

		// must not surface as an unobserved exception after the timeout
		source.SetException(new InvalidOperationException("late failure"));
		await source.Task.ContinueWith(_ => { }, TaskScheduler.Default);
		Assert.IsTrue(source.Task.IsFaulted);
	}

	private static async Task RunStopping(FakeLifetimeDiagnosticsService fake,
		FakeIWebLogger logger)
	{
		var services = new ServiceCollection();
		var cts = new CancellationTokenSource();
		services.AddSingleton<IHostApplicationLifetime>(
			new FakeHostApplicationLifetime(cts.Token));
		services.AddSingleton<ILifetimeDiagnosticsService>(fake);
		services.AddSingleton<IWebLogger>(logger);
		var appBuilder = new FakeApplicationBuilder(services.BuildServiceProvider());

		TimeApplicationRunning.SetRunningTime(appBuilder, DateTime.UtcNow);
		await cts.CancelAsync();
		cts.Dispose();
	}

	private sealed class FakeHostApplicationLifetime(CancellationToken applicationStopping)
		: IHostApplicationLifetime
	{
		public CancellationToken ApplicationStarted => CancellationToken.None;
		public CancellationToken ApplicationStopped => CancellationToken.None;
		public CancellationToken ApplicationStopping { get; } = applicationStopping;

		public void StopApplication()
		{
			throw new NotImplementedException();
		}
	}

	private sealed class FakeApplicationBuilder(IServiceProvider serviceProvider)
		: IApplicationBuilder
	{
		public IApplicationBuilder Use(Func<RequestDelegate, RequestDelegate> middleware)
		{
			throw new NotImplementedException();
		}

		public IApplicationBuilder New()
		{
			throw new NotImplementedException();
		}

		public RequestDelegate Build()
		{
			throw new NotImplementedException();
		}

		public IServiceProvider ApplicationServices { get; set; } = serviceProvider;
		public IFeatureCollection ServerFeatures { get; } = new FeatureCollection();

		public IDictionary<string, object?> Properties { get; } =
			new Dictionary<string, object?>();
	}
}
