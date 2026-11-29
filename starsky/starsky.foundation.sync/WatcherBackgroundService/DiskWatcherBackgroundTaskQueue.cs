using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using starsky.foundation.worker.Backends;
using starsky.foundation.injection;
using starsky.foundation.sync.Metrics;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;

namespace starsky.foundation.sync.WatcherBackgroundService;

/// <summary>
///     @see: https://learn.microsoft.com/en-us/dotnet/core/extensions/queue-service
/// </summary>
[Service(typeof(IDiskWatcherBackgroundTaskQueue),
	InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class DiskWatcherBackgroundTaskQueue : IDiskWatcherBackgroundTaskQueue
{
	public const string QueueName = QueueNames.DiskWatcher;

	private readonly IBaseBackgroundTaskQueue _backend;
	private readonly DiskWatcherBackgroundTaskQueueMetrics _metrics;

	public DiskWatcherBackgroundTaskQueue(IServiceScopeFactory scopeFactory,
		IQueueBackendFactory? queueBackendFactory = null)
	{
		_backend = queueBackendFactory?.Create(QueueName) ?? new InMemoryQueueBackend();
		// Resolve the metrics through a short-lived scope and dispose it right away.
		// Creating a scope without disposing it keeps it (and everything it created)
		// alive as long as this singleton. That is safe here because DiskWatcherBackgroundTaskQueueMetrics is a
		// singleton owned by the root container, so it outlives the scope.
		// Do not resolve scoped services this way: they would be disposed with the scope.
		using var scope = scopeFactory.CreateScope();
		_metrics = scope.ServiceProvider.GetRequiredService<DiskWatcherBackgroundTaskQueueMetrics>();
	}

	public int Count()
	{
		return _backend.Count();
	}

	public ValueTask QueueJobAsync(BackgroundTaskQueueJob job)
	{
		return _backend.QueueJobAsync(job);
	}

	public async ValueTask<BackgroundTaskQueueJob> DequeueJobAsync(
		CancellationToken cancellationToken)
	{
		var workItem = await _backend.DequeueJobAsync(cancellationToken);
		_metrics.Value = Count();
		return workItem;
	}
}
