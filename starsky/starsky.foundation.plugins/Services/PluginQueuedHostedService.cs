using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.worker.Helpers;

namespace starsky.foundation.plugins.Services;

/// <summary>
///     Worker of the plugin queue; handlers are the registered IBackgroundJobHandler's
/// </summary>
[Service(typeof(IHostedService), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class PluginQueuedHostedService(
	IPluginBackgroundTaskQueue taskQueue,
	IWebLogger logger,
	IServiceScopeFactory scopeFactory) : BackgroundService
{
	protected override Task ExecuteAsync(CancellationToken stoppingToken)
	{
		return ProcessTaskQueue.ProcessTaskQueueAsync(taskQueue, logger, stoppingToken,
			scopeFactory);
	}
}
