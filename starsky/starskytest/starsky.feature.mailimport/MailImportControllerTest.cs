using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport;
using starsky.feature.mailimport.Controllers;
using starsky.feature.mailimport.Services;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportControllerTest
{
	private static (MailImportController, FakeIUpdateBackgroundTaskQueue) Create(
	params MailImportAccountSettings[] accounts)
	{
		var fake = new FakeIUpdateBackgroundTaskQueue();
		var settings = new AppSettings
		{
			MailImport = new MailImportSettings { Accounts = [.. accounts] }
		};
		return (new MailImportController(new FakeIMailImportService(), fake, settings), fake);
	}

	[TestMethod]
	public void Status_DoesNotContainPassword()
	{
		var (controller, _) = Create(new MailImportAccountSettings
		{
			Id = "a",
			Password = "super-secret-value",
			Cron = "0 * * * *"
		});

		var result = controller.GetStatus() as OkObjectResult;

		Assert.IsNotNull(result);
		Assert.DoesNotContain("super-secret-value", System.Text.Json.JsonSerializer.Serialize(result.Value));
	}

	[TestMethod]
	public async Task SyncAll_NoneEnabled_BadRequest()
	{
		var (controller, _) = Create(new MailImportAccountSettings { Id = "a" });
		Assert.IsInstanceOfType<BadRequestObjectResult>(
			await controller.TriggerSyncAll());
	}

	[TestMethod]
	public async Task SyncAll_Enabled_Ok()
	{
		var (controller, _) = Create(new MailImportAccountSettings { Id = "a", Enabled = true });
		Assert.IsInstanceOfType<AcceptedResult>(
			await controller.TriggerSyncAll());
	}

	[TestMethod]
	public async Task Sync_Unknown_NotFound()
	{
		var (controller, _) = Create();
		Assert.IsInstanceOfType<NotFoundObjectResult>(
			await controller.TriggerSync("x"));
	}

	[TestMethod]
	public async Task Sync_Disabled_BadRequest()
	{
		var (controller, fake) = Create(new MailImportAccountSettings { Id = "a" });
		Assert.IsInstanceOfType<BadRequestObjectResult>(
			await controller.TriggerSync("a"));
		Assert.IsNull(fake.LastQueuedJob);
	}

	[TestMethod]
	public async Task Sync_Enabled_RunsManual()
	{
		var (controller, fake) = Create(new MailImportAccountSettings { Id = "a", Enabled = true });
		Assert.IsInstanceOfType<AcceptedResult>(await controller.TriggerSync("a"));
		Assert.AreEqual(MailImportBackgroundJobHandler.MailImport, fake.LastQueuedJob?.JobType);
		Assert.Contains("\"a\"", fake.LastQueuedJob?.PayloadJson ?? string.Empty);
	}

	[TestMethod]
	public async Task SyncAll_MailImportNull_BadRequest()
	{
		var controller = new MailImportController(new FakeIMailImportService(),
			new FakeIUpdateBackgroundTaskQueue(), new AppSettings { MailImport = null });
		Assert.IsInstanceOfType<BadRequestObjectResult>(await controller.TriggerSyncAll());
	}

	private static (MailImportController, FakeIUpdateBackgroundTaskQueue) TenantController(
		string requestTenant)
	{
		var queue = new FakeIUpdateBackgroundTaskQueue();
		var settings = new AppSettings
		{
			MailImport = new MailImportSettings
			{
				Accounts =
				[
					new MailImportAccountSettings { Id = "mine", Enabled = true, TenantId = "acme" },
					new MailImportAccountSettings { Id = "default-one", Enabled = true }
				]
			}
		};
		var service = new FakeIMailImportService();
		service.LastSyncResults["mine"] = new MailImportResult { AccountId = "mine" };
		service.LastSyncResults["default-one"] = new MailImportResult { AccountId = "default-one" };
		var context = new TenantContext();
		context.SetTenant(requestTenant, false);
		return (new MailImportController(service, queue, settings, context), queue);
	}

	[TestMethod]
	public void Status_OnlyShowsTheAccountsOfTheTenant()
	{
		var (controller, _) = TenantController("acme");

		var result = controller.GetStatus() as OkObjectResult;

		var json = System.Text.Json.JsonSerializer.Serialize(result?.Value);
		Assert.Contains("\"id\":\"mine\"", json);
		Assert.DoesNotContain("default-one", json);
	}

	[TestMethod]
	public async Task TriggerSync_AccountOfAnotherTenant_NotFound()
	{
		var (controller, queue) = TenantController("acme");

		Assert.IsInstanceOfType<NotFoundObjectResult>(await controller.TriggerSync("default-one"));
		Assert.IsNull(queue.LastQueuedJob);
	}

	[TestMethod]
	public async Task TriggerSyncAll_TenantWithoutAccounts_BadRequest()
	{
		var (controller, queue) = TenantController("beta");

		Assert.IsInstanceOfType<BadRequestObjectResult>(await controller.TriggerSyncAll());
		Assert.IsNull(queue.LastQueuedJob);
	}
}
