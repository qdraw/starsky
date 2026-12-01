using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;

namespace starsky.foundation.worker.Helpers;

public static class ProcessTaskQueue
{
	public const int PriorityLaneUpdate = 1;
	public const int PriorityLaneDiskWatcher = 2;
	public const int PriorityLaneThumbnail = 3;

	/// <summary>
	///     Poll delay used when the queue is empty and no interval wait took place,
	///     otherwise the loop would spin without ever yielding the thread
	/// </summary>
	internal static readonly TimeSpan EmptyQueuePollInterval = TimeSpan.FromMilliseconds(100);

	public static readonly BoundedChannelOptions DefaultBoundedChannelOptions =
		new(int.MaxValue) { FullMode = BoundedChannelFullMode.Wait };

	public static Tuple<TimeSpan, double> RoundUp(AppSettings appSettings)
	{
		if ( appSettings.UseDiskWatcherIntervalInMilliseconds <= 0 )
		{
			return new Tuple<TimeSpan, double>(TimeSpan.Zero, 0);
		}

		var current = DateTime.UtcNow.TimeOfDay.TotalMilliseconds;
		var atMinuteInBlock = current % appSettings.UseDiskWatcherIntervalInMilliseconds;
		var msToAdd = appSettings.UseDiskWatcherIntervalInMilliseconds - atMinuteInBlock;
		return new Tuple<TimeSpan, double>(TimeSpan.FromMilliseconds(msToAdd), current);
	}

	public static async Task ProcessBatchedLoopAsync(
		IBaseBackgroundTaskQueue taskQueue, IWebLogger logger, AppSettings appSettings,
		CancellationToken cancellationToken, IServiceScopeFactory? scopeFactory = null)
	{
		await Task.Yield();

		while ( !cancellationToken.IsCancellationRequested )
		{
			try
			{
				var (secondsToWait, _) = RoundUp(appSettings);
				var hasWaited = secondsToWait.TotalMilliseconds > 10;
				if ( hasWaited )
				{
					await Task.Delay(secondsToWait, cancellationToken);
				}

				var taskQueueCount = taskQueue.Count();
				if ( taskQueueCount <= 0 )
				{
					if ( !hasWaited )
					{
						await Task.Delay(EmptyQueuePollInterval, cancellationToken);
					}

					continue;
				}

				var toDoItems = new List<BackgroundTaskQueueJob>();

				for ( var i = 0; i < taskQueueCount; i++ )
				{
					var queueJob = await taskQueue.DequeueJobAsync(cancellationToken);
					toDoItems.Add(queueJob);
				}

				var afterDistinct = DistinctJobs(toDoItems);

				foreach ( var queueJob in afterDistinct )
				{
					var name = taskQueue.GetType().ToString().Split(".").LastOrDefault();
					logger.LogInformation($"[{name}] next task: {queueJob.MetaData}");

					await ExecuteTask(queueJob, logger, null, cancellationToken, scopeFactory);
				}

				logger.LogInformation(
					$"[{taskQueue.GetType().ToString().Split(".").LastOrDefault()}] next done & wait ");
			}
			catch ( OperationCanceledException )
			{
				// Also catches TaskCanceledException (a subclass). Channel.ReadAsync throws a
				// plain OperationCanceledException when the token is already canceled, which
				// would otherwise fault the hosted service during shutdown.
				// The loop condition ends the loop when cancellation was requested.
			}
		}
	}

	/// <summary>
	///     Remove duplicate jobs that were queued in the same batch, the first one is kept.
	///     Jobs are duplicates when they have the same tenant, JobType and the same non-empty MetaData
	///     (e.g. the disk watcher raises multiple events for one path, and the sync reads the
	///     current state of the disk when the job runs).
	///     Jobs without MetaData are never merged: they have nothing to compare on, and
	///     grouping them on null would silently drop unrelated jobs
	/// </summary>
	/// <param name="jobs">jobs in the order they were queued</param>
	/// <returns>jobs without duplicates, in the original order</returns>
	internal static List<BackgroundTaskQueueJob> DistinctJobs(IEnumerable<BackgroundTaskQueueJob> jobs)
	{
		return jobs.DistinctBy(job => string.IsNullOrEmpty(job.MetaData)
			? job.JobId.ToString()
			: $"{job.TenantId}|{job.JobType}|{job.MetaData}").ToList();
	}

	private static async Task ExecuteTask(
		BackgroundTaskQueueJob? queueJob,
		IWebLogger logger,
		IBaseBackgroundTaskQueue? taskQueue, CancellationToken cancellationToken,
		IServiceScopeFactory? scopeFactory = null)
	{
		var activity = CreateActivity(queueJob?.TraceParentId, queueJob?.MetaData);
		var activityStarted = false;

		try
		{
			if ( taskQueue != null )
			{
				queueJob = await taskQueue.DequeueJobAsync(cancellationToken);
				activity = CreateActivity(queueJob.TraceParentId, queueJob.MetaData);
			}

			if ( queueJob == null )
			{
				throw new InvalidOperationException("Queued job is null");
			}

			activity.Start();
			activityStarted = true;
			var executed = await TryExecuteViaRegisteredHandlersAsync(scopeFactory, queueJob,
				cancellationToken);

			if ( !executed )
			{
				throw new InvalidOperationException(
					$"No handler mapping for job type: {queueJob.JobType}");
			}
		}
		catch ( OperationCanceledException )
		{
			// do nothing! Prevent throwing if stoppingToken was signaled
		}
		catch ( Exception ex )
		{
			logger.LogError(ex, $"Error occurred executing task work item. {ex.Message}");
		}
		finally
		{
			// Also stop on failure or cancellation, otherwise the activity of a failed job
			// never gets an end time. Only stop what was started (not when dequeue failed).
			if ( activityStarted )
			{
				StopActivity(activity);
			}
		}
	}

	private static Activity CreateActivity(string? parentTraceId, string? metaData)
	{
		metaData ??= nameof(ProcessTaskQueue);
		var activity = new Activity(metaData);
		if ( parentTraceId == null )
		{
			return activity;
		}

		activity.SetParentId(parentTraceId);
		return activity;
	}

	private static void StopActivity(Activity activity)
	{
		if ( activity.Duration == TimeSpan.Zero )
		{
			activity.SetEndTime(DateTime.UtcNow);
		}

		activity.Stop();
	}

	public static async Task ProcessTaskQueueAsync(IBaseBackgroundTaskQueue taskQueue,
		IWebLogger logger, CancellationToken cancellationToken,
		IServiceScopeFactory? scopeFactory = null)
	{
		logger.LogInformation($"Queued Hosted Service {taskQueue.GetType().Name} is " +
		                      $"starting on {Environment.MachineName}");

		while ( !cancellationToken.IsCancellationRequested )
		{
			await ExecuteTask(null!, logger, taskQueue, cancellationToken, scopeFactory);
		}
	}

	internal static async Task<bool> TryExecuteViaRegisteredHandlersAsync(
		IServiceScopeFactory? scopeFactory,
		BackgroundTaskQueueJob queueJob,
		CancellationToken cancellationToken)
	{
		if ( scopeFactory == null || string.IsNullOrWhiteSpace(queueJob.JobType) )
		{
			return false;
		}

		// the job runs as the tenant that queued it (scoped services and the ambient tenant)
		using var scope = scopeFactory.CreateTenantScope(queueJob.TenantId);
		var handlers = scope.ServiceProvider.GetServices<IBackgroundJobHandler>();
		var handler = handlers.FirstOrDefault(h => h.JobType == queueJob.JobType);
		if ( handler == null )
		{
			return false;
		}

		// a disabled or deleted tenant does no background work (jobs may still be queued)
		var registry = scope.ServiceProvider.GetService<ITenantRegistry>();
		if ( registry != null && !registry.IsActive(queueJob.TenantId) )
		{
			// the durable item is already removed on dequeue: say so, a silent drop looks like a bug
			scope.ServiceProvider.GetService<IWebLogger>()?.LogInformation(
				$"[ProcessTaskQueue] skipped {queueJob.JobType} job: tenant " +
				$"'{queueJob.TenantId}' is not active");
			return true;
		}

		TenantAmbient.Set(queueJob.TenantId);
		try
		{
			await handler.ExecuteAsync(queueJob.PayloadJson, cancellationToken);
		}
		finally
		{
			TenantAmbient.Reset();
		}

		return true;
	}
}
