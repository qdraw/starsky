using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport.Controllers;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportControllerTest
{
	private static (MailImportController, FakeIMailImportService) Create(
		params MailImportAccountSettings[] accounts)
	{
		var fake = new FakeIMailImportService();
		var settings = new AppSettings
		{
			MailImport = new MailImportSettings { Accounts = [.. accounts] }
		};
		return ( new MailImportController(fake, settings), fake );
	}

	[TestMethod]
	public void Status_DoesNotContainPassword()
	{
		var (controller, _) = Create(new MailImportAccountSettings
		{
			Id = "a", Password = "super-secret-value", Cron = "0 * * * *"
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
			await controller.TriggerSyncAll(CancellationToken.None));
	}

	[TestMethod]
	public async Task SyncAll_Enabled_Ok()
	{
		var (controller, _) = Create(new MailImportAccountSettings { Id = "a", Enabled = true });
		Assert.IsInstanceOfType<OkObjectResult>(
			await controller.TriggerSyncAll(CancellationToken.None));
	}

	[TestMethod]
	public async Task Sync_Unknown_NotFound()
	{
		var (controller, _) = Create();
		Assert.IsInstanceOfType<NotFoundObjectResult>(
			await controller.TriggerSync("x", CancellationToken.None));
	}

	[TestMethod]
	public async Task Sync_Disabled_BadRequest()
	{
		var (controller, fake) = Create(new MailImportAccountSettings { Id = "a" });
		Assert.IsInstanceOfType<BadRequestObjectResult>(
			await controller.TriggerSync("a", CancellationToken.None));
		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public async Task Sync_Enabled_RunsManual()
	{
		var (controller, fake) = Create(new MailImportAccountSettings { Id = "a", Enabled = true });
		Assert.IsInstanceOfType<OkObjectResult>(
			await controller.TriggerSync("a", CancellationToken.None));
		Assert.AreEqual("a", fake.Calls[0].id);
	}
}
