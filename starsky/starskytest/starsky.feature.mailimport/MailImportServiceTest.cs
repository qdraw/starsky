using System;
using System.Collections.Generic;
using System.Threading;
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
	public TestContext TestContext { get; set; } = null!;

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
		var result = await service.SyncAsync("nope", MailImportTriggerType.Manual, TestContext.CancellationToken);
		Assert.IsTrue(result.SkippedNoInput);
	}

	[TestMethod]
	public async Task Sync_Disabled_DoesNotConnect()
	{
		var (service, client, _) = Create(Account(false));
		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);
		Assert.IsTrue(result.SkippedNoInput);
		Assert.AreEqual(0, client.OpenCount);
	}

	[TestMethod]
	public async Task Sync_ImportsOnlyMatchingExtensions_AndCleansUp()
	{
		var (service, client, import) = Create(Account());
		client.Attachments = [Att("1", "Track One.GPX"), Att("2", "photo.jpg")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);

		Assert.IsTrue(result.Success);
		Assert.AreEqual(1, result.AttachmentsFound);
		Assert.AreEqual(1, result.AttachmentsImportedSuccessfully);
		Assert.AreEqual("track-one.gpx", result.SuccessfulFiles.Single());
		Assert.AreEqual("acc", import.Calls.Single().settings.Origin);
		Assert.IsTrue(client.Disposed);
		Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(
			Path.GetDirectoryName(import.Calls.Single().paths.Single()))));
		Assert.IsTrue(service.GetLastSyncResults().ContainsKey("acc"));
	}

	[TestMethod]
	public async Task Sync_SecondRun_SkipsProcessed()
	{
		var (service, client, import) = Create(Account());
		client.Attachments = [Att("1", "a.gpx")];

		await service.SyncAsync("acc", MailImportTriggerType.Scheduled, TestContext.CancellationToken);
		var second = await service.SyncAsync("acc", MailImportTriggerType.Scheduled, TestContext.CancellationToken);

		Assert.AreEqual(1, second.AttachmentsSkipped);
		Assert.HasCount(1, import.Calls);
	}

	[TestMethod]
	public async Task Sync_AlreadyImported_IsSkippedNotFailed()
	{
		var (service, client, _) = Create(Account(), ImportStatus.IgnoredAlreadyImported);
		client.Attachments = [Att("1", "a.gpx")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Scheduled, TestContext.CancellationToken);

		Assert.IsTrue(result.Success);
		Assert.AreEqual(1, result.AttachmentsSkipped);
	}

	[TestMethod]
	public async Task Sync_ImportFails_IsFailed()
	{
		var (service, client, _) = Create(Account(), ImportStatus.FileError);
		client.Attachments = [Att("1", "a.gpx")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);

		Assert.IsFalse(result.Success);
		Assert.AreEqual(1, result.AttachmentsFailed);
	}

	[TestMethod]
	public async Task Sync_DownloadFailure_ContinuesWithNext()
	{
		var (service, client, _) = Create(Account());
		client.Attachments = [Att("1", "a.gpx"), Att("2", "b.gpx")];
		client.ThrowOnDownloadFor.Add("1");

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);

		Assert.AreEqual(1, result.AttachmentsFailed);
		Assert.AreEqual(1, result.AttachmentsImportedSuccessfully);
	}

	[TestMethod]
	public async Task Sync_ConnectionFailure_ReturnsError()
	{
		var (service, client, _) = Create(Account());
		client.ThrowOnOpen = true;

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);

		Assert.IsFalse(result.Success);
		Assert.Contains(e => e.Contains("login failed"), result.Errors);
	}

	[TestMethod]
	public async Task Sync_WhileRunning_SecondCallIsRejected()
	{
		var (service, client, _) = Create(Account());
		var gate = new TaskCompletionSource();
		client.OpenGate = gate.Task;

		var first = service.SyncAsync("acc", MailImportTriggerType.Scheduled, TestContext.CancellationToken);
		while ( client.OpenCount == 0 )
		{
			await Task.Delay(5, TestContext.CancellationToken);
		}

		var second = await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);
		Assert.IsTrue(service.IsSyncInProgress);
		Assert.Contains(e => e.Contains("already in progress"), second.Errors);

		gate.SetResult();
		await first;
		Assert.IsFalse(service.IsSyncInProgress);
	}

	[TestMethod]
	public async Task Sync_Cancelled_ReturnsResult()
	{
		var (service, _, _) = Create(Account());
		using var cts = new CancellationTokenSource();
		await cts.CancelAsync();

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual, cts.Token);

		Assert.Contains(e => e == "Cancelled", result.Errors);
	}

	[TestMethod]
	public async Task Sync_UsesStructureOfAccount()
	{
		var account = Account();
		account.Structure = "/yyyy/MM/yyyy_MM_dd/{filenamebase}.ext";
		var (service, client, import) = Create(account);
		client.Attachments = [Att("1", "a.gpx")];

		await service.SyncAsync("acc", MailImportTriggerType.Manual, TestContext.CancellationToken);

		Assert.AreEqual(account.Structure, import.Calls.Single().settings.Structure);
	}

	[TestMethod]
	public async Task SyncAll_RunsEnabledAccounts()
	{
		var (service, client, _) = Create(Account());
		client.Attachments = [Att("1", "a.gpx")];
		var results = await service.SyncAllAsync(MailImportTriggerType.Manual, TestContext.CancellationToken);
		Assert.HasCount(1, results);
	}

	[TestMethod]
	public void FilterExtensions_EmptyKeepsAll()
	{
		var list = new List<MailAttachment> { Att("1", "a.jpg") };
		Assert.HasCount(1, MailImportService.FilterExtensions(list, new MailImportAccountSettings()));
	}

	[TestMethod]
	public void FilterExtensions_DottedListEntries_StillMatch()
	{
		var list = new List<MailAttachment> { Att("1", "a.GPX"), Att("2", "b.jpg") };
		var account = new MailImportAccountSettings();
		// the binder adds to the existing list and skips the setter
		account.Extensions.Add(".gpx");

		var result = MailImportService.FilterExtensions(list, account);

		Assert.HasCount(1, result);
		Assert.AreEqual("a.GPX", result[0].FileName);
	}

	[TestMethod]
	public async Task Sync_ImporterReturnsNothing_IsFailedUnknown()
	{
		var (service, client, import) = Create(Account());
		import.ImporterFunc = (_, _) => [];
		client.Attachments = [Att("1", "a.gpx")];

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual,
			TestContext.CancellationToken);

		Assert.AreEqual(1, result.AttachmentsFailed);
		Assert.Contains("Unknown", result.Errors[0]);
	}

	[TestMethod]
	public async Task Sync_NoMailImportSettings_Skipped()
	{
		var service = new MailImportService(
			new ServiceCollection().BuildServiceProvider()
				.GetRequiredService<IServiceScopeFactory>(), new FakeMailImportClient(),
			new FakeIWebLogger(), new AppSettings { MailImport = null });

		var result = await service.SyncAsync("acc", MailImportTriggerType.Manual,
			TestContext.CancellationToken);
		var all = await service.SyncAllAsync(MailImportTriggerType.Manual,
			TestContext.CancellationToken);

		Assert.IsTrue(result.SkippedNoInput);
		Assert.IsEmpty(all);
	}
}
