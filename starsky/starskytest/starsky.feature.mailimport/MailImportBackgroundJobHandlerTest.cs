using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.mailimport.Services;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailImportBackgroundJobHandlerTest
{
	[TestMethod]
	public async Task ExecuteAsync_AccountId_SyncsOneAccount()
	{
		var fake = new FakeIMailImportService();
		await new MailImportBackgroundJobHandler(fake).ExecuteAsync("{\"AccountId\":\"a\"}",
			CancellationToken.None);

		Assert.AreEqual("a", fake.Calls[0].id);
	}

	[TestMethod]
	public async Task ExecuteAsync_NoPayload_SyncsAll()
	{
		var fake = new FakeIMailImportService();
		await new MailImportBackgroundJobHandler(fake).ExecuteAsync(null,
			CancellationToken.None);

		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public async Task ExecuteAsync_NullJsonPayload_SyncsAll()
	{
		var fake = new FakeIMailImportService();
		await new MailImportBackgroundJobHandler(fake).ExecuteAsync("null",
			CancellationToken.None);

		Assert.IsEmpty(fake.Calls);
	}

	[TestMethod]
	public void JobType_IsStable()
	{
		Assert.AreEqual("MailImport.Sync.v1",
			new MailImportBackgroundJobHandler(new FakeIMailImportService()).JobType);
	}
}
