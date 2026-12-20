using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport;
using starsky.feature.mailimport.Services;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportScheduledServiceTest
{
	private static AppSettings Settings(MailImportAccountSettings account) =>
		new() { MailImport = new MailImportSettings { Accounts = [account] } };

	[TestMethod]
	public async Task Run_NoScheduledAccounts_ReturnsFalse()
	{
		var fake = new FakeIMailImportService();
		var service = new MailImportScheduledService(fake, new FakeIWebLogger(),
			Settings(new MailImportAccountSettings { Id = "a", Enabled = true }));

		Assert.IsFalse(await service.RunAsync(CancellationToken.None));
		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public async Task Run_Frequency_TriggersScheduledSync()
	{
		var fake = new FakeIMailImportService();
		var account = new MailImportAccountSettings
		{
			Id = "a",
			Enabled = true,
			SyncFrequencyMinutes = 0.001 // ~60ms
		};
		var service = new MailImportScheduledService(fake, new FakeIWebLogger(),
			Settings(account));
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

		Assert.IsTrue(await service.RunAsync(cts.Token));

		Assert.IsNotEmpty(fake.Calls);
		Assert.AreEqual(MailImportTriggerType.Scheduled, fake.Calls[0].trigger);
	}

	[TestMethod]
	public async Task Run_SyncThrows_KeepsRunning()
	{
		var fake = new FakeIMailImportService { ThrowOnSync = true };
		var logger = new FakeIWebLogger();
		var account = new MailImportAccountSettings
		{
			Id = "a",
			Enabled = true,
			SyncFrequencyMinutes = 0.001
		};
		var service = new MailImportScheduledService(fake, logger, Settings(account));
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

		await service.RunAsync(cts.Token);

		Assert.IsGreaterThan(1, fake.Calls.Count);
		Assert.IsNotEmpty(logger.TrackedExceptions);
	}

	[TestMethod]
	public async Task StartAsync_NoAccounts_CompletesAndStops()
	{
		var service = new MailImportScheduledService(new FakeIMailImportService(),
			new FakeIWebLogger(), new AppSettings());
		await service.StartAsync(CancellationToken.None);

		// no accounts: the work ends by itself, stopping first would cancel it before it ran
		await ( service.ExecuteTask ?? Task.CompletedTask );
		await service.StopAsync(CancellationToken.None);

		Assert.IsTrue(service.ExecuteTask?.IsCompletedSuccessfully);
	}

	[TestMethod]
	public async Task Run_InvalidCron_StopsWithoutSync()
	{
		var fake = new FakeIMailImportService();
		var logger = new FakeIWebLogger();
		var account = new MailImportAccountSettings
		{
			Id = "a",
			Enabled = true,
			Cron = "garbage",
			SyncFrequencyMinutes = 0.001
		};
		var service = new MailImportScheduledService(fake, logger, Settings(account));

		await service.RunAsync(CancellationToken.None);

		Assert.IsEmpty(fake.Calls);
		Assert.IsNotEmpty(logger.TrackedExceptions);
	}

	[TestMethod]
	public async Task Run_DelayLongerThanMax_WaitsInChunksWithoutSync()
	{
		var fake = new FakeIMailImportService();
		var account = new MailImportAccountSettings
		{
			Id = "a",
			Enabled = true,
			SyncFrequencyHours = 1
		};
		var service = new MailImportScheduledService(fake, new FakeIWebLogger(),
			Settings(account))
		{ MaxDelay = TimeSpan.FromMilliseconds(30) };
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

		await service.RunAsync(cts.Token);

		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public async Task Run_MailImportSettingsNull_ReturnsFalse()
	{
		var fake = new FakeIMailImportService();
		var service = new MailImportScheduledService(fake, new FakeIWebLogger(),
			new AppSettings { MailImport = null });

		Assert.IsFalse(await service.RunAsync(CancellationToken.None));
		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public async Task RunAccount_AlreadyCancelled_DoesNotSync()
	{
		var fake = new FakeIMailImportService();
		var account = new MailImportAccountSettings
		{
			Id = "a",
			Enabled = true,
			SyncFrequencyMinutes = 0.001
		};
		var service = new MailImportScheduledService(fake, new FakeIWebLogger(),
			Settings(account));
		using var cts = new CancellationTokenSource();
		await cts.CancelAsync();

		await service.RunAccountAsync(account, cts.Token);

		Assert.IsEmpty(fake.Calls);
	}
}
