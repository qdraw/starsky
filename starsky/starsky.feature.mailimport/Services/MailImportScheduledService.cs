using System.Runtime.CompilerServices;
using Microsoft.Extensions.Hosting;
using starsky.feature.mailimport.Helpers;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;

[assembly: InternalsVisibleTo("starskytest")]

namespace starsky.feature.mailimport.Services;

[Service(typeof(IHostedService), InjectionLifetime = InjectionLifetime.Singleton)]
public class MailImportScheduledService(
	IMailImportService mailImportService,
	IWebLogger logger,
	AppSettings appSettings) : BackgroundService
{
	private static readonly TimeSpan MaxDelay = TimeSpan.FromDays(1);

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		await RunAsync(stoppingToken);
	}

	public async Task<bool> RunAsync(CancellationToken stoppingToken)
	{
		var accounts = appSettings.MailImport?.GetEnabledScheduledAccounts() ?? [];
		if ( accounts.Count == 0 )
		{
			logger.LogInformation(
				"[MailImportScheduledService] No enabled scheduled accounts, will not run");
			return false;
		}

		await Task.WhenAll(accounts.Select(a => RunAccountAsync(a, stoppingToken)));
		return true;
	}

	internal async Task RunAccountAsync(MailImportAccountSettings account,
		CancellationToken stoppingToken)
	{
		while ( !stoppingToken.IsCancellationRequested )
		{
			var delay = MailImportScheduleHelper.GetNextDelay(account, DateTime.Now);
			if ( delay == null )
			{
				logger.LogError($"[MailImportScheduledService] '{account.Id}' has an invalid " +
								$"schedule (Cron: '{account.Cron}'), stopped");
				return;
			}

			logger.LogInformation($"[MailImportScheduledService] '{account.Id}' next run " +
								  $"in {delay.Value.TotalMinutes:F1} minutes");
			try
			{
				// Task.Delay throws above ~49 days, which would end in a hot retry loop
				var wait = delay.Value > MaxDelay ? MaxDelay : delay.Value;
				await Task.Delay(wait, stoppingToken);
				if ( wait < delay.Value )
				{
					continue;
				}

				await mailImportService.SyncAsync(account.Id, MailImportTriggerType.Scheduled,
					stoppingToken);
			}
			catch ( OperationCanceledException )
			{
				return;
			}
			catch ( Exception ex )
			{
				// keep the schedule alive, the next occurrence retries
				logger.LogError(ex, $"[MailImportScheduledService] '{account.Id}': {ex.Message}");
			}
		}
	}
}
