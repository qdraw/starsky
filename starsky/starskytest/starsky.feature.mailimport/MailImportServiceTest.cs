using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport;
using starsky.feature.mailimport.Services;
using starsky.foundation.database.Models;
using starsky.foundation.import.Interfaces;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportServiceTest
{
	private static MailImportAccountSettings Account(bool enabled = true) =>
		new() { Id = "acc", Enabled = enabled, Extensions = ["gpx"], Structure = string.Empty };

	private static (MailImportService, FakeMailImportClient, FakeIImportForImportTest)
		Create(MailImportAccountSettings account, ImportStatus status = ImportStatus.Ok)
	{
		var client = new FakeMailImportClient();
		var import = new FakeIImportForImportTest
		{
			ImporterFunc = (_, _) => [new ImportIndexItem { Status = status }]
		};
		var services = new ServiceCollection();
		services.AddScoped<IImport>(_ => import);
		var scopeFactory = services.BuildServiceProvider()
			.GetRequiredService<IServiceScopeFactory>();
		var appSettings = new AppSettings
		{
			MailImport = new MailImportSettings { Accounts = [account] }
		};
		return ( new MailImportService(scopeFactory, client, new FakeIWebLogger(), appSettings),
			client, import );
	}

	private static MailAttachment Att(string key, string name) =>
		new() { Key = key, FileName = name };

	[TestMethod]
	public async Task Sync_UnknownAccount()
	{
		var (service, _, _) = Create(Account());
		var result = await service.SyncAsync("nope", MailImportTriggerType.Manual);
		Assert.IsTrue(result.SkippedNoInput);
	}

	[TestMethod]
	public async Task Sync_Disabled_DoesNotConnect()
	{
		var (service, client, _) = Create(Account(false));
		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual);
		Assert.IsTrue(result.SkippedNoInput);
		Assert.AreEqual(0, client.OpenCount);
	}

	[TestMethod]
	public async Task Sync_ImportsOnlyMatchingExtensions_AndCleansUp()
	{
		var (service, client, import) = Create(Account());
		client.Attachments = [Att("1", "Track One.GPX"), Att("2", "photo.jpg")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual);

		Assert.IsTrue(result.Success);
		Assert.AreEqual(1, result.AttachmentsFound);
		Assert.AreEqual(1, result.AttachmentsImportedSuccessfully);
		Assert.AreEqual("track-one.gpx", result.SuccessfulFiles.Single());
		Assert.AreEqual("acc", import.Calls.Single().settings.Origin);
		Assert.IsTrue(client.Disposed);
		Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(
			Path.GetDirectoryName(import.Calls.Single().paths.Single()))));
		Assert.IsTrue(service.LastSyncResults.ContainsKey("acc"));
	}

	[TestMethod]
	public async Task Sync_SecondRun_SkipsProcessed()
	{
		var (service, client, import) = Create(Account());
		client.Attachments = [Att("1", "a.gpx")];

		await service.SyncAsync("acc", MailImportTriggerType.Scheduled);
		var second = await service.SyncAsync("acc", MailImportTriggerType.Scheduled);

		Assert.AreEqual(1, second.AttachmentsSkipped);
		Assert.HasCount(1, import.Calls);
	}

	[TestMethod]
	public async Task Sync_AlreadyImported_IsSkippedNotFailed()
	{
		var (service, client, _) = Create(Account(), ImportStatus.IgnoredAlreadyImported);
		client.Attachments = [Att("1", "a.gpx")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Scheduled);

		Assert.IsTrue(result.Success);
		Assert.AreEqual(1, result.AttachmentsSkipped);
	}

	[TestMethod]
	public async Task Sync_ImportFails_IsFailed()
	{
		var (service, client, _) = Create(Account(), ImportStatus.FileError);
		client.Attachments = [Att("1", "a.gpx")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual);

		Assert.IsFalse(result.Success);
		Assert.AreEqual(1, result.AttachmentsFailed);
	}

	[TestMethod]
	public async Task Sync_DownloadFailure_ContinuesWithNext()
	{
		var (service, client, _) = Create(Account());
		client.Attachments = [Att("1", "a.gpx"), Att("2", "b.gpx")];
		client.ThrowOnDownloadFor.Add("1");

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual);

		Assert.AreEqual(1, result.AttachmentsFailed);
		Assert.AreEqual(1, result.AttachmentsImportedSuccessfully);
	}

	[TestMethod]
	public async Task Sync_ConnectionFailure_ReturnsError()
	{
		var (service, client, _) = Create(Account());
		client.ThrowOnOpen = true;

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual);

		Assert.IsFalse(result.Success);
		Assert.Contains(e => e.Contains("login failed"), result.Errors);
	}

	[TestMethod]
	public async Task SyncAll_RunsEnabledAccounts()
	{
		var (service, client, _) = Create(Account());
		client.Attachments = [Att("1", "a.gpx")];
		var results = await service.SyncAllAsync(MailImportTriggerType.Manual);
		Assert.HasCount(1, results);
	}

	[TestMethod]
	public void FilterExtensions_EmptyKeepsAll()
	{
		var list = new List<MailAttachment> { Att("1", "a.jpg") };
		Assert.HasCount(1, MailImportService.FilterExtensions(list, new MailImportAccountSettings()));
	}
}
