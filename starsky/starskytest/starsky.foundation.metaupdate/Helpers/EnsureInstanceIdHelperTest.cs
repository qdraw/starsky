using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Models;
using starsky.foundation.metaupdate.Helpers;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.metaupdate.Helpers;

[TestClass]
public sealed class EnsureInstanceIdHelperTest
{
	private static EnsureInstanceIdHelper Create(
		Dictionary<string, string> idsByPath, out FakeReadMetaInstanceId readMeta)
	{
		readMeta = new FakeReadMetaInstanceId(idsByPath);
		return new EnsureInstanceIdHelper(readMeta);
	}

	[TestMethod]
	public async Task EnsureAsync_Missing_GeneratesAndAddsToList()
	{
		var item = new FileIndexItem("/test.jpg");
		var input = new List<string> { "tags" };

		var result = await Create([], out _)
			.EnsureAsync(item, input);

		Assert.StartsWith("xmp.iid:", item.InstanceId!);
		Assert.AreSequenceEqual(new List<string> { "tags", "instanceid" }, result);
		// input list is not changed
		Assert.HasCount(1, input);
	}

	[TestMethod]
	public async Task EnsureAsync_Existing_NotChanged()
	{
		var item = new FileIndexItem("/test.jpg") { InstanceId = "xmp.iid:existing" };
		var input = new List<string> { "tags" };

		var result = await Create([], out var readMeta)
			.EnsureAsync(item, input);

		Assert.AreEqual("xmp.iid:existing", item.InstanceId);
		Assert.AreSequenceEqual(new List<string> { "tags" }, result);
		Assert.IsEmpty(readMeta.Reads);
	}

	[TestMethod]
	public async Task EnsureAsync_FileHasId_UsedAndNotInList()
	{
		var item = new FileIndexItem("/test.jpg");
		var ids = new Dictionary<string, string> { { "/test.jpg", "xmp.iid:main" } };

		var result = await Create(ids, out _)
			.EnsureAsync(item, ["tags"]);

		Assert.AreEqual("xmp.iid:main", item.InstanceId);
		Assert.AreSequenceEqual(new List<string> { "tags" }, result);
	}
}
