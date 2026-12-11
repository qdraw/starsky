using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using starsky.feature.packagetelemetry.Interfaces;
using starsky.foundation.platform.Interfaces;

namespace starsky.Helpers;

public static class TimeApplicationRunning
{
	private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

	public static void SetRunningTime(IApplicationBuilder app, DateTime startTime)
	{
		var lifetime = app.ApplicationServices
			.GetRequiredService<IHostApplicationLifetime>();

		lifetime.ApplicationStopping.Register(() =>
		{
			using var scope = app.ApplicationServices.CreateScope();
			var diagnostics = scope.ServiceProvider
				.GetRequiredService<ILifetimeDiagnosticsService>();
			var logger = scope.ServiceProvider.GetService<IWebLogger>();

			// Wait for the task: the scope (and its DbContext) is disposed when this callback
			// returns. A fire-and-forget call runs against a closed connection and ends as
			// an unobserved AggregateException in Sentry, without any hint of its origin.
			try
			{
				var task = diagnostics.AddOrUpdateApplicationStopping(startTime);
				if ( !task.Wait(ShutdownTimeout) )
				{
					// the scope is disposed after this callback; observe a later failure
					// so it does not surface as an unobserved task exception
					_ = task.ContinueWith(t => _ = t.Exception,
						TaskContinuationOptions.OnlyOnFaulted);
					logger?.LogInformation(
						"[TimeApplicationRunning] Saving the application stopping time " +
						$"timed out after {ShutdownTimeout.TotalSeconds}s");
				}
			}
			catch ( Exception exception ) when ( exception is AggregateException
				                                     or TaskCanceledException )
			{
				// Expected on shutdown: the database connection can already be closed
				logger?.LogInformation(exception.GetBaseException(),
					"[TimeApplicationRunning] Could not save the application stopping " +
					"time during shutdown (database already closed?)");
			}
		});
	}
}
