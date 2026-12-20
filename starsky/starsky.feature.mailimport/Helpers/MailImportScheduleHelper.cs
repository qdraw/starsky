using NCrontab;
using starsky.foundation.platform.Models;

namespace starsky.feature.mailimport.Helpers;

public static class MailImportScheduleHelper
{
	/// <summary>
	///     Parse a cron expression with 5 fields, or 6 fields when it starts with seconds
	/// </summary>
	public static CrontabSchedule? ParseCron(string? cron)
	{
		if ( string.IsNullOrWhiteSpace(cron) )
		{
			return null;
		}

		var fields = cron.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return CrontabSchedule.TryParse(cron,
			new CrontabSchedule.ParseOptions { IncludingSeconds = fields.Length == 6 });
	}

	public static bool IsValidCron(string? cron)
	{
		return ParseCron(cron) != null;
	}

	/// <summary>
	///     Time to wait until the next run. Cron takes priority over the frequency.
	/// </summary>
	/// <param name="account">settings</param>
	/// <param name="localNow">server local time (cron is evaluated in local time)</param>
	/// <returns>null when there is no (valid) schedule</returns>
	public static TimeSpan? GetNextDelay(MailImportAccountSettings account, DateTime localNow)
	{
		if ( !string.IsNullOrWhiteSpace(account.Cron) )
		{
			var schedule = ParseCron(account.Cron);
			// an invalid cron should not silently fall back to another schedule
			return schedule == null
				? null
				: schedule.GetNextOccurrence(localNow) - localNow;
		}

		if ( account.SyncFrequencyMinutes > 0 )
		{
			return TimeSpan.FromMinutes(account.SyncFrequencyMinutes);
		}

		return account.SyncFrequencyHours > 0
			? TimeSpan.FromHours(account.SyncFrequencyHours)
			: null;
	}
}
