using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Helpers;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class SuggestedTagsMergerTest
{
	[TestMethod]
	[DataRow(null, "a,b", null, null, "a, b")]
	[DataRow("x", "a", null, null, "x, a")]
	[DataRow("x, a", "A,b", null, null, "x, a, b")] // duplicate, case-insensitive
	[DataRow("", "a,b", "A", null, "b")] // already a tag
	[DataRow("", "a,b", null, "b", "a")] // rejected by the user
	[DataRow("x", "", null, null, "x")]
	public void Merge_Cases(string? suggested, string plugin, string? tags, string? rejected,
		string expected)
	{
		var pluginTags = plugin.Split(',', System.StringSplitOptions.RemoveEmptyEntries);

		Assert.AreEqual(expected, SuggestedTagsMerger.Merge(suggested, pluginTags, tags, rejected));
	}

	[TestMethod]
	public void Merge_StaysWithinTheColumnLength_AndNeverCutsATag()
	{
		var many = new string[200];
		for ( var i = 0; i < many.Length; i++ )
		{
			many[i] = $"tag-number-{i}";
		}

		var result = SuggestedTagsMerger.Merge(null, many, null, null);

		Assert.IsLessThanOrEqualTo(SuggestedTagsMerger.MaxLength, result.Length);
		Assert.StartsWith("tag-number-0, tag-number-1", result);
		foreach ( var part in result.Split(", ") )
		{
			Assert.StartsWith("tag-number-", part);
			Assert.IsGreaterThanOrEqualTo(0, System.Array.IndexOf(many, part));
		}
	}
}
