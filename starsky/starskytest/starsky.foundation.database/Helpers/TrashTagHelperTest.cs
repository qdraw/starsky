using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Helpers;
using starsky.foundation.database.Models;

namespace starskytest.starsky.foundation.database.Helpers;

[TestClass]
public sealed class TrashTagHelperTest
{
	[TestMethod]
	[DataRow("!delete!", "", true)]
	[DataRow("holiday, !delete!, sea", "holiday, sea", true)]
	[DataRow("holiday", "holiday", false)]
	[DataRow("", "", false)]
	public void RemoveTrashTag(string tags, string expectedTags, bool expected)
	{
		var item = new FileIndexItem { Tags = tags };

		var result = TrashTagHelper.RemoveTrashTag(item);

		Assert.AreEqual(expected, result);
		Assert.AreEqual(expectedTags, item.Tags);
	}
}
