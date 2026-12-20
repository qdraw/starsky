using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.platform.Models;

namespace starsky.feature.mailimport.Controllers;

[Authorize]
[ApiController]
[Route("api/mail-import")]
public class MailImportController(IMailImportService mailImportService, AppSettings appSettings)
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
			lastSyncResults = mailImportService.LastSyncResults
		});
	}

	/// <summary>
	///     Trigger a manual sync for all enabled accounts
	/// </summary>
	[HttpPost("sync")]
	public async Task<IActionResult> TriggerSyncAll(CancellationToken cancellationToken)
	{
		if ( _settings.GetEnabledAccounts().Count == 0 )
		{
			return BadRequest(new { message = "No mail import accounts are enabled" });
		}

		var results = await mailImportService.SyncAllAsync(MailImportTriggerType.Manual,
			cancellationToken);
		return Ok(new { results });
	}

	/// <summary>
	///     Trigger a manual sync for one account
	/// </summary>
	[HttpPost("sync/{accountId}")]
	public async Task<IActionResult> TriggerSync(string accountId,
		CancellationToken cancellationToken)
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

		return Ok(await mailImportService.SyncAsync(accountId, MailImportTriggerType.Manual,
			cancellationToken));
	}
}
