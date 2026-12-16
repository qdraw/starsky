using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using starsky.foundation.injection;
using starsky.foundation.plugins.Interfaces;

namespace starsky.foundation.plugins.Services;

/// <summary>
///     Loads the configured plugins when the web host starts. A broken plugin is logged and
///     skipped, it never prevents Starsky from starting
/// </summary>
[Service(typeof(IHostedService), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class PluginStartupHostedService(IServiceScopeFactory scopeFactory) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
	{
		// registry is a singleton, a scope is only needed to resolve it from a singleton service
		using var scope = scopeFactory.CreateScope();
		scope.ServiceProvider.GetRequiredService<IPluginRegistry>().Load();
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken)
	{
		return Task.CompletedTask;
	}
}
