using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport.Services;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportBackgroundJobHandlerTest
{
	[TestMethod]
	public async Task ExecuteAsync_AccountId_SyncsOneAccount()
	{
		var fake = new FakeIMailImportService();
		await new MailImportBackgroundJobHandler(fake, new AppSettings()).ExecuteAsync("{\"AccountId\":\"a\"}",
			CancellationToken.None);

		Assert.AreEqual("a", fake.Calls[0].id);
	}

	[TestMethod]
	public async Task ExecuteAsync_NoPayload_SyncsAll()
	{
		var fake = new FakeIMailImportService();
		await new MailImportBackgroundJobHandler(fake, new AppSettings()).ExecuteAsync(null,
			CancellationToken.None);

		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public async Task ExecuteAsync_NullJsonPayload_SyncsAll()
	{
		var fake = new FakeIMailImportService();
		await new MailImportBackgroundJobHandler(fake, new AppSettings()).ExecuteAsync("null",
			CancellationToken.None);

		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public void JobType_IsStable()
	{
		Assert.AreEqual("MailImport.Sync.v1",
			new MailImportBackgroundJobHandler(new FakeIMailImportService(), new AppSettings()).JobType);
	}

	[TestMethod]
	public async Task ExecuteAsync_NoPayload_SyncsAllOfTheTenantOfTheJob()
	{
		var fake = new FakeIMailImportService();
		TenantAmbient.Set("acme");
		try
		{
			await new MailImportBackgroundJobHandler(fake, new AppSettings()).ExecuteAsync(null,
				CancellationToken.None);
		}
		finally
		{
			TenantAmbient.Reset();
		}

		Assert.AreEqual("acme", fake.TenantCalls.Single().tenantId);
	}

	[TestMethod]
	public async Task ExecuteAsync_AccountOfAnotherTenant_NotSynced()
	{
		var fake = new FakeIMailImportService();
		var settings = new AppSettings
		{
			MailImport = new MailImportSettings
			{
				Accounts = [new MailImportAccountSettings { Id = "a", TenantId = "acme" }]
			}
		};

		await new MailImportBackgroundJobHandler(fake, settings).ExecuteAsync(
			"{\"AccountId\":\"a\"}", CancellationToken.None);

		Assert.IsEmpty(fake.Calls);
	}
}
