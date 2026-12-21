using System.Collections.Generic;
using System.Linq;
using starsky.foundation.platform.Tenancy;

namespace starsky.foundation.platform.Models;

/// <summary>
///     Configuration for importing attachments from mailboxes (IMAP)
/// </summary>
public class MailImportSettings
{
	/// <summary>
	///     List of mailbox configurations
	/// </summary>
	public List<MailImportAccountSettings> Accounts { get; set; } = [];

	/// <summary>
	///     All enabled accounts, also the ones without a schedule (manual use only)
	/// </summary>
	public List<MailImportAccountSettings> GetEnabledAccounts()
	{
		return Accounts.Where(p => p.Enabled).ToList();
	}

	/// <summary>
	///     The accounts that import into one tenant
	/// </summary>
	public List<MailImportAccountSettings> GetAccountsOfTenant(string tenantId)
	{
		return Accounts.Where(p => p.TenantId == tenantId).ToList();
	}

	/// <summary>
	///     For the scheduler: enabled accounts that have a cron or a frequency
	/// </summary>
	public List<MailImportAccountSettings> GetEnabledScheduledAccounts()
	{
		return Accounts.Where(p => p.Enabled && p.HasSchedule).ToList();
	}
}

/// <summary>
///     Configuration for a single mailbox
/// </summary>
public class MailImportAccountSettings
{
	private List<string> _extensions = [];

	/// <summary>
	///     Unique identifier for this account configuration
	/// </summary>
	public string Id { get; set; } = string.Empty;

	/// <summary>
	///     The tenant that receives the imported files (and sees this account). Empty is the
	///     default tenant. The configuration itself is process wide: only a platform
	///     administrator can change it when there is more than one tenant
	/// </summary>
	public string TenantId
	{
		get;
		set => field = string.IsNullOrWhiteSpace(value)
			? TenantIdHelper.DefaultTenantId
			: value.Trim().ToLowerInvariant();
	} = TenantIdHelper.DefaultTenantId;

	/// <summary>
	///     Enable or disable this account
	/// </summary>
	public bool Enabled { get; set; }

	/// <summary>
	///     Preset: Gmail, Outlook, ICloud, Yahoo or Imap (custom, uses Host and Port)
	/// </summary>
	public string Provider { get; set; } = "Imap";

	/// <summary>
	///     Overwrites the host of the preset, required for Provider 'Imap'
	/// </summary>
	public string Host { get; set; } = string.Empty;

	/// <summary>
	///     Overwrites the port of the preset, 0 is the preset value (993)
	/// </summary>
	public int Port { get; set; }

	/// <summary>
	///     Use TLS; when false STARTTLS is used when the server offers it
	/// </summary>
	public bool UseSsl { get; set; } = true;

	/// <summary>
	///     Login name, mostly the mail address
	/// </summary>
	public string Username { get; set; } = string.Empty;

	/// <summary>
	///     Password; for Gmail an app password
	/// </summary>
	public string Password { get; set; } = string.Empty;

	/// <summary>
	///     IMAP folder to read
	/// </summary>
	public string Mailbox { get; set; } = "INBOX";

	/// <summary>
	///     Cron expression (5 fields, or 6 when starting with seconds) in server local time,
	///     e.g. "0 * * * *" for every hour. Takes priority over the frequency settings
	/// </summary>
	public string Cron { get; set; } = string.Empty;

	/// <summary>
	///     Frequency in minutes (used when Cron is empty, takes priority over hours)
	/// </summary>
	public double SyncFrequencyMinutes { get; set; }

	/// <summary>
	///     Frequency in hours (used when Cron is empty and minutes is 0)
	/// </summary>
	public int SyncFrequencyHours { get; set; }

	/// <summary>
	///     Only look at mails received within this number of hours
	/// </summary>
	public int LookbackHours { get; set; } = 60;

	/// <summary>
	///     Only Gmail: mail must have this label. Empty is no filter
	/// </summary>
	public string RequiredLabel { get; set; } = string.Empty;

	/// <summary>
	///     Overwrite the import structure, empty uses the default structure
	/// </summary>
	public string Structure { get; set; } = string.Empty;

	/// <summary>
	///     If used, only attachments with these extensions are imported (e.g. gpx)
	///     If empty all attachments are imported
	/// </summary>
	public List<string> Extensions
	{
		get => _extensions;
		set => _extensions = value.Select(e => e.TrimStart('.')).ToList();
	}

	public bool HasSchedule => !string.IsNullOrWhiteSpace(Cron) ||
							   SyncFrequencyMinutes > 0 || SyncFrequencyHours > 0;
}
