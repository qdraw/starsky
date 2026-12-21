using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport.Helpers;
using starsky.foundation.platform.Models;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailHelpersTest
{
	[TestMethod]
	[DataRow("Dag één avondrit 9-8-2019.gpx", "dag-één-avondrit-9-8-2019.gpx")]
	[DataRow("  My Track.GPX ", "my-track.gpx")]
	[DataRow("../../etc/passwd", "passwd")]
	[DataRow("a  --  b.gpx", "a-b.gpx")]
	[DataRow("???", "attachment")]
	[DataRow(null, "attachment")]
	public void Slugify(string? input, string expected)
	{
		Assert.AreEqual(expected, MailAttachmentFileNameHelper.Slugify(input));
	}

	[TestMethod]
	[DataRow("Gmail", "", 0, "imap.gmail.com", 993)]
	[DataRow("outlook", "", 0, "outlook.office365.com", 993)]
	[DataRow("Imap", "mail.example.com", 143, "mail.example.com", 143)]
	[DataRow("Gmail", "custom.example.com", 0, "custom.example.com", 993)]
	[DataRow("Imap", "", 0, null, 993)]
	public void Resolve(string provider, string host, int port, string? expectedHost,
		int expectedPort)
	{
		var result = MailProviderPresets.Resolve(new MailImportAccountSettings
		{
			Provider = provider,
			Host = host,
			Port = port
		});
		Assert.AreEqual(expectedHost, result.host);
		Assert.AreEqual(expectedPort, result.port);
	}

	[TestMethod]
	public void Settings_ScheduledAccounts()
	{
		var settings = new MailImportSettings
		{
			Accounts =
			[
				new MailImportAccountSettings { Id = "a", Enabled = true, Cron = "0 * * * *" },
				new MailImportAccountSettings { Id = "b", Enabled = true },
				new MailImportAccountSettings { Id = "c", Cron = "0 * * * *" }
			]
		};
		Assert.HasCount(2, settings.GetEnabledAccounts());
		Assert.HasCount(1, settings.GetEnabledScheduledAccounts());
	}

	[TestMethod]
	public void Extensions_TrimDot()
	{
		var account = new MailImportAccountSettings { Extensions = [".gpx", "kml"] };
		Assert.AreSequenceEqual(["gpx", "kml"], account.Extensions);
	}

	[TestMethod]
	public void CloneToDisplay_HidesPassword()
	{
		var appSettings = new AppSettings
		{
			MailImport = new MailImportSettings
			{
				Accounts = [new MailImportAccountSettings { Password = "secret" }]
			}
		};
		Assert.AreEqual(AppSettings.CloneToDisplaySecurityWarning,
			appSettings.CloneToDisplay().MailImport?.Accounts[0].Password);
	}

	[TestMethod]
	public void CloneToDisplay_NoMailImport_DoesNotThrow()
	{
		var appSettings = new AppSettings { MailImport = null };
		Assert.IsNull(appSettings.CloneToDisplay().MailImport);
	}
}
