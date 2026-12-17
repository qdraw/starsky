using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Models;
using starsky.foundation.worker.Helpers;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;
using starskytest.FakeMocks;
using starskytest.starsky.foundation.worker.Services;

namespace starskytest.starsky.foundation.worker.Helpers;

[TestClass]
public class ProcessTaskQueueTest
{
	[TestMethod]
	public void RoundUp_ShouldBeLowerThanValue()
	{
		var t = ProcessTaskQueue.RoundUp(new AppSettings
		{
			UseDiskWatcherIntervalInMilliseconds = 20000
		});
		Assert.IsLessThanOrEqualTo(20000, t.Item1.TotalMilliseconds);
	}

	[TestMethod]
	public async Task TryExecuteViaRegisteredHandlersAsync_NoHandlersRegistered_ReturnsFalse()
	{
		// Arrange: a scope factory without any IBackgroundJobHandler registrations
		var scopeFactory = new FakeIServiceScopeFactory();
		var queueJob = new BackgroundTaskQueueJob
		{
			JobType = "NoHandler",
			PayloadJson = "{}",
			MetaData = "meta"
		};

		// Act: 
		var result = await ProcessTaskQueue.TryExecuteViaRegisteredHandlersAsync(scopeFactory,
			queueJob,
			CancellationToken.None);

		// Assert
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task
		TryExecuteViaRegisteredHandlersAsync_HandlerWithDifferentJobType_ReturnsFalse()
	{
		// Arrange: register a handler whose JobType does not match the queued job
		var scopeFactory = new FakeIServiceScopeFactory(null, services =>
		{
			// Register the same TestUpdateBackgroundJobHandler used elsewhere in tests
			services.AddScoped<TestUpdateBackgroundJobHandler>();
			services.AddScoped<IBackgroundJobHandler, TestUpdateBackgroundJobHandler>();
		});

		var queueJob = new BackgroundTaskQueueJob
		{
			JobType = "DifferentJobType",
			PayloadJson = "{}",
			MetaData = "meta"
		};

		// Act
		var result = await ProcessTaskQueue.TryExecuteViaRegisteredHandlersAsync(scopeFactory,
			queueJob,
			CancellationToken.None);


		// Assert
		Assert.IsFalse(result);
	}

	[TestMethod]
	public void RoundUp_WrongInput()
	{
		var t = ProcessTaskQueue.RoundUp(new AppSettings
		{
			UseDiskWatcherIntervalInMilliseconds = 0
		});
		Assert.AreEqual(0, t.Item1.TotalMilliseconds);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_NothingIn()
	{
		using var source = new CancellationTokenSource();
		var token = source.Token;

		var fakeService = new FakeDiskWatcherUpdateBackgroundTaskQueue();
		var logger = new FakeIWebLogger();
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 0 };

		source.CancelAfter(TimeSpan.FromSeconds(2));

		await ProcessTaskQueue.ProcessBatchedLoopAsync(fakeService, logger, appSettings, token);

		Assert.AreEqual(0, fakeService.DequeueAsyncCounter);
		Assert.AreEqual(0, fakeService.DequeueAsyncCounter);
	}

	[TestMethod]
	public void DistinctJobs_SameJobTypeAndMetaData_KeepsFirst()
	{
		var first = new BackgroundTaskQueueJob { JobType = "a", MetaData = "from:/1", PayloadJson = "1" };
		var second = new BackgroundTaskQueueJob { JobType = "a", MetaData = "from:/1", PayloadJson = "2" };

		var result = ProcessTaskQueue.DistinctJobs([first, second]);

		Assert.HasCount(1, result);
		Assert.AreSame(first, result[0]);
	}

	[TestMethod]
	public void DistinctJobs_SameMetaDataDifferentJobType_KeepsBoth()
	{
		var result = ProcessTaskQueue.DistinctJobs([
			new BackgroundTaskQueueJob { JobType = "a", MetaData = "from:/1" },
			new BackgroundTaskQueueJob { JobType = "b", MetaData = "from:/1" }
		]);

		Assert.HasCount(2, result);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	public void DistinctJobs_NoMetaData_NeverMerged(string? metaData)
	{
		var result = ProcessTaskQueue.DistinctJobs([
			new BackgroundTaskQueueJob { JobType = "a", MetaData = metaData },
			new BackgroundTaskQueueJob { JobType = "a", MetaData = metaData }
		]);

		Assert.HasCount(2, result);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_JobsWithoutMetaData_AreAllExecuted()
	{
		// Arrange: 3 queued jobs that all have an empty MetaData (as the fake queue returns)
		var handler = new CountingJobHandler();
		var scopeFactory = new FakeIServiceScopeFactory(null,
			services => services.AddSingleton<IBackgroundJobHandler>(handler));
		var fakeService = new FakeDiskWatcherUpdateBackgroundTaskQueue(null, 3);
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 0 };

		using var source = new CancellationTokenSource();
		source.CancelAfter(TimeSpan.FromSeconds(1));

		// Act
		await ProcessTaskQueue.ProcessBatchedLoopAsync(fakeService, new FakeIWebLogger(),
			appSettings, source.Token, scopeFactory);

		// Assert: grouping on a null/empty MetaData used to run only the first job
		Assert.AreEqual(3, fakeService.DequeueAsyncCounter);
		Assert.AreEqual(3, handler.ExecutedCount);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_PlainOperationCanceledException_EndsWithoutThrowing()
	{
		// Arrange: Channel.ReadAsync throws a plain OperationCanceledException (not a
		// TaskCanceledException) when the token is canceled while dequeuing
		using var source = new CancellationTokenSource();
		var queue = new CancelingDequeueQueue(source);
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 0 };

		// Act: must complete instead of throwing during shutdown
		await ProcessTaskQueue.ProcessBatchedLoopAsync(queue, new FakeIWebLogger(), appSettings,
			source.Token);

		// Assert
		Assert.AreEqual(1, queue.DequeueCounter);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_HandlerThrows_ActivityIsStopped()
	{
		// Arrange
		var handler = new ActivityCapturingThrowingHandler();
		var scopeFactory = new FakeIServiceScopeFactory(null,
			services => services.AddSingleton<IBackgroundJobHandler>(handler));
		var fakeService = new FakeDiskWatcherUpdateBackgroundTaskQueue(null, 1);
		var logger = new FakeIWebLogger();
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 0 };

		using var source = new CancellationTokenSource();
		source.CancelAfter(TimeSpan.FromSeconds(1));

		// Act
		await ProcessTaskQueue.ProcessBatchedLoopAsync(fakeService, logger, appSettings,
			source.Token, scopeFactory);

		// Assert: the failure is logged and the activity of the failed job is still stopped
		Assert.IsNotEmpty(logger.TrackedExceptions);
		Assert.IsNotNull(handler.CapturedActivity);
		Assert.IsTrue(handler.CapturedActivity.IsStopped);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_NothingIn_IntervalZero_DoesNotBusyLoop()
	{
		using var source = new CancellationTokenSource();
		var fakeService = new FakeDiskWatcherUpdateBackgroundTaskQueue();
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 0 };

		source.CancelAfter(TimeSpan.FromSeconds(1));

		await ProcessTaskQueue.ProcessBatchedLoopAsync(fakeService, new FakeIWebLogger(),
			appSettings, source.Token);

		// A busy loop would poll millions of times; polling every 100ms is about 10
		Assert.IsLessThan(50, fakeService.CountCalledCounter);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_NothingIn_CanceledDuringWait()
	{
		using var source = new CancellationTokenSource();
		var token = source.Token;

		var fakeService = new FakeDiskWatcherUpdateBackgroundTaskQueue();
		var logger = new FakeIWebLogger();
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 11 };

		source.CancelAfter(TimeSpan.FromSeconds(2));

		// canceled in await Task.Delay
		await ProcessTaskQueue.ProcessBatchedLoopAsync(fakeService, logger, appSettings, token);

		Assert.AreEqual(0, fakeService.DequeueAsyncCounter);
		Assert.AreEqual(0, fakeService.DequeueAsyncCounter);
	}

	[TestMethod]
	[Timeout(10000, CooperativeCancellation = true)]
	public async Task ProcessBatchedLoopAsyncTest_ItemsIn()
	{
		using var source = new CancellationTokenSource();
		var token = source.Token;

		var fakeService = new FakeDiskWatcherUpdateBackgroundTaskQueue(null, 2);
		var logger = new FakeIWebLogger();
		var appSettings = new AppSettings { UseDiskWatcherIntervalInMilliseconds = 0 };

		source.CancelAfter(TimeSpan.FromSeconds(2));

		await ProcessTaskQueue.ProcessBatchedLoopAsync(fakeService, logger, appSettings, token);

		Assert.AreNotEqual(0, fakeService.DequeueAsyncCounter);
		Assert.AreEqual(2, fakeService.DequeueAsyncCounter);
	}

	[TestMethod]
	public async Task ExecuteTask_NullQueuedJob_ThrowsInvalidOperationException()
	{
		var mi = typeof(ProcessTaskQueue).GetMethod("ExecuteTask",
			BindingFlags.NonPublic | BindingFlags.Static);

		Assert.IsNotNull(mi, "Could not find private static ExecuteTask method");

		var logger = new FakeIWebLogger();

		// Parameters: (BackgroundTaskQueueJob? queueJob, IWebLogger logger, IBaseBackgroundTaskQueue? taskQueue,
		// CancellationToken cancellationToken, IServiceScopeFactory? scopeFactory)
		var parameters = new object?[] { null, logger, null, CancellationToken.None, null };

		var task = ( Task ) mi.Invoke(null, parameters)!;

		// Execute the task - the method catches exceptions internally and logs them
		await task.ConfigureAwait(false);

		// The implementation logs the exception via logger.LogError(ex, ...)
		Assert.IsNotEmpty(logger.TrackedExceptions,
			"Logger should have recorded at least one exception");
		var recorded = logger.TrackedExceptions[0];
		Assert.IsNotNull(recorded.Item1);
		Assert.Contains("Queued job is null", recorded.Item1.Message,
			"Exception message should contain 'Queued job is null'");
		Assert.Contains("Error occurred executing task work item", recorded.Item2 ?? string.Empty,
			"Log message should indicate error executing task work item");
	}
}

internal sealed class CountingJobHandler : IBackgroundJobHandler
{
	public int ExecutedCount { get; private set; }

	// same JobType as the job returned by FakeDiskWatcherUpdateBackgroundTaskQueue
	public string JobType => "Fake.Noop";

	public Task ExecuteAsync(string? payloadJson, CancellationToken cancellationToken)
	{
		ExecutedCount++;
		return Task.CompletedTask;
	}
}

internal sealed class CancelingDequeueQueue(CancellationTokenSource source) : IBaseBackgroundTaskQueue
{
	public int DequeueCounter { get; private set; }

	public int Count()
	{
		return 1;
	}

	public ValueTask QueueJobAsync(BackgroundTaskQueueJob job)
	{
		return ValueTask.CompletedTask;
	}

	public ValueTask<BackgroundTaskQueueJob> DequeueJobAsync(CancellationToken cancellationToken)
	{
		DequeueCounter++;
		source.Cancel();
		throw new OperationCanceledException(cancellationToken);
	}
}

internal sealed class ActivityCapturingThrowingHandler : IBackgroundJobHandler
{
	public Activity? CapturedActivity { get; private set; }

	// same JobType as the job returned by FakeDiskWatcherUpdateBackgroundTaskQueue
	public string JobType => "Fake.Noop";

	public Task ExecuteAsync(string? payloadJson, CancellationToken cancellationToken)
	{
		CapturedActivity = Activity.Current;
		throw new InvalidOperationException("handler failed");
	}
}
