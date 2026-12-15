using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.injection;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.worker.Backends;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;

namespace starsky.foundation.plugins.Services;

/// <summary>
///     Backend (in-memory, database or RabbitMQ) follows the usual setting:
///     app__Queue__Queues__Plugins=Database
/// </summary>
[Service(typeof(IPluginBackgroundTaskQueue), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class PluginBackgroundTaskQueue(IQueueBackendFactory? queueBackendFactory = null)
	: IPluginBackgroundTaskQueue
{
	private readonly IBaseBackgroundTaskQueue _backend =
		queueBackendFactory?.Create(QueueNames.Plugins) ?? new InMemoryQueueBackend();

	public int Count()
	{
		return _backend.Count();
	}

	public ValueTask QueueJobAsync(BackgroundTaskQueueJob job)
	{
		return _backend.QueueJobAsync(job);
	}

	public ValueTask<BackgroundTaskQueueJob> DequeueJobAsync(CancellationToken cancellationToken)
	{
		return _backend.DequeueJobAsync(cancellationToken);
	}
}
