using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using starsky.feature.mailimport.Interfaces;
using starsky.feature.mailimport.Services;
using starsky.foundation.platform.Models;
using starsky.foundation.worker.Helpers;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;

namespace starsky.feature.mailimport.Controllers;

[Authorize]
[ApiController]
[Route("api/mail-import")]
public class MailImportController(
	IMailImportService mailImportService,
	IUpdateBackgroundTaskQueue queue,
	AppSettings appSettings)
	: ControllerBase
{
	private readonly MailImportSettings _settings = appSettings.MailImport ?? new MailImportSettings();

	/// <summary>
	///     Status of all accounts, without credentials
	/// </summary>
	[HttpGet("status")]
	public IActionResult GetStatus()
	{
		return Ok(new
		{
			accounts = _settings.Accounts.Select(a => new
			{
				id = a.Id,
				enabled = a.Enabled,
				provider = a.Provider,
				mailbox = a.Mailbox,
				cron = a.Cron,
				syncFrequencyMinutes = a.SyncFrequencyMinutes,
				syncFrequencyHours = a.SyncFrequencyHours
			}),
			isSyncInProgress = mailImportService.IsSyncInProgress,
			lastSyncResults = mailImportService.GetLastSyncResults()
		});
	}

	/// <summary>
	///     Trigger a manual sync for all enabled accounts
	/// </summary>
	[HttpPost("sync")]
	public async Task<IActionResult> TriggerSyncAll()
	{
		if ( _settings.GetEnabledAccounts().Count == 0 )
		{
			return BadRequest(new { message = "No mail import accounts are enabled" });
		}

		// not tied to the request: a long import would hit proxy timeouts
		await Enqueue(null);
		return Accepted(new { message = "Sync started, see status" });
	}

	/// <summary>
	///     Trigger a manual sync for one account
	/// </summary>
	[HttpPost("sync/{accountId}")]
	public async Task<IActionResult> TriggerSync(string accountId)
	{
		var account = _settings.Accounts.FirstOrDefault(p => p.Id == accountId);
		if ( account == null )
		{
			return NotFound(new { message = $"Account '{accountId}' not found" });
		}

		if ( !account.Enabled )
		{
			return BadRequest(new { message = $"Account '{accountId}' is disabled" });
		}

		await Enqueue(accountId);
		return Accepted(new { message = "Sync started, see status" });
	}

	private async Task Enqueue(string? accountId)
	{
		await queue.QueueJobAsync(new BackgroundTaskQueueJob
		{
			PriorityLane = ProcessTaskQueue.PriorityLaneUpdate,
			JobType = MailImportBackgroundJobHandler.MailImport,
			PayloadJson = JsonSerializer.Serialize(
				new MailImportBackgroundPayload { AccountId = accountId })
		});
	}
}
