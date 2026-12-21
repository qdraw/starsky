using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport.Helpers;
using starsky.foundation.platform.Models;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportScheduleHelperTest
{
	[TestMethod]
	[DataRow("0 * * * *", true)]
	[DataRow("*/5 8-18 * * 1-5", true)]
	[DataRow("30 0 * * * *", true)] // with seconds
	[DataRow("not a cron", false)]
	[DataRow("61 * * * *", false)]
	[DataRow("", false)]
	[DataRow(null, false)]
	public void IsValidCron(string? cron, bool expected)
	{
		Assert.AreEqual(expected, MailImportScheduleHelper.IsValidCron(cron));
	}

	[TestMethod]
	public void GetNextDelay_Cron_NextFullHour()
	{
		var account = new MailImportAccountSettings { Cron = "0 * * * *" };
		var delay = MailImportScheduleHelper.GetNextDelay(account, new DateTime(2026, 1, 1, 10, 15, 0));
		Assert.AreEqual(TimeSpan.FromMinutes(45), delay);
	}

	[TestMethod]
	public void GetNextDelay_CronTakesPriorityOverFrequency()
	{
		var account = new MailImportAccountSettings { Cron = "0 * * * *", SyncFrequencyMinutes = 1 };
		var delay = MailImportScheduleHelper.GetNextDelay(account, new DateTime(2026, 1, 1, 10, 15, 0));
		Assert.AreEqual(TimeSpan.FromMinutes(45), delay);
	}

	[TestMethod]
	public void GetNextDelay_InvalidCron_NoFallback()
	{
		var account = new MailImportAccountSettings { Cron = "nope", SyncFrequencyMinutes = 1 };
		Assert.IsNull(MailImportScheduleHelper.GetNextDelay(account, DateTime.Now));
	}

	[TestMethod]
	public void GetNextDelay_MinutesBeforeHours()
	{
		var account = new MailImportAccountSettings
		{
			SyncFrequencyMinutes = 5,
			SyncFrequencyHours = 2
		};
		Assert.AreEqual(TimeSpan.FromMinutes(5),
			MailImportScheduleHelper.GetNextDelay(account, DateTime.Now));
	}

	[TestMethod]
	public void GetNextDelay_Hours()
	{
		var account = new MailImportAccountSettings { SyncFrequencyHours = 2 };
		Assert.AreEqual(TimeSpan.FromHours(2),
			MailImportScheduleHelper.GetNextDelay(account, DateTime.Now));
	}

	[TestMethod]
	public void GetNextDelay_NoSchedule()
	{
		Assert.IsNull(MailImportScheduleHelper.GetNextDelay(new MailImportAccountSettings(),
			DateTime.Now));
	}
}
