using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using starsky.feature.mailimport.Interfaces;
using starsky.feature.mailimport.Services;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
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
	AppSettings appSettings,
	ITenantContext? tenantContext = null)
	: ControllerBase
{
	private readonly MailImportSettings _settings = appSettings.MailImport ?? new MailImportSettings();

	// an account imports into one tenant: the other tenants do not see it, or its results
	private string TenantId => tenantContext?.TenantId ?? TenantIdHelper.DefaultTenantId;

	// a controller lives for one request: compute once
	private List<MailImportAccountSettings>? _accountsOfTenant;

	private List<MailImportAccountSettings> AccountsOfTenant =>
		_accountsOfTenant ??= _settings.GetAccountsOfTenant(TenantId);

	/// <summary>
	///     Status of the accounts of this tenant, without credentials
	/// </summary>
	[HttpGet("status")]
	public IActionResult GetStatus()
	{
		return Ok(new
		{
			accounts = AccountsOfTenant.Select(a => new
			{
				id = a.Id,
				enabled = a.Enabled,
				provider = a.Provider,
				mailbox = a.Mailbox,
				cron = a.Cron,
				syncFrequencyMinutes = a.SyncFrequencyMinutes,
				syncFrequencyHours = a.SyncFrequencyHours
			}),
			isSyncInProgress = mailImportService.IsSyncInProgressForTenant(TenantId),
			lastSyncResults = GetLastResultsOfTenant()
		});
	}

	private Dictionary<string, MailImportResult> GetLastResultsOfTenant()
	{
		var ids = AccountsOfTenant.Select(a => a.Id).ToHashSet();
		return mailImportService.GetLastSyncResults()
			.Where(p => ids.Contains(p.Key))
			.ToDictionary(p => p.Key, p => p.Value);
	}

	/// <summary>
	///     Trigger a manual sync for all enabled accounts of this tenant
	/// </summary>
	[HttpPost("sync")]
	public async Task<IActionResult> TriggerSyncAll()
	{
		if ( !AccountsOfTenant.Exists(a => a.Enabled) )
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
		var account = AccountsOfTenant.FirstOrDefault(p => p.Id == accountId);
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

	// the job carries the tenant of this request (BackgroundTaskQueueJob.TenantId)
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
