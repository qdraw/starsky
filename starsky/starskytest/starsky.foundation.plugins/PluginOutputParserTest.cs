using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Helpers;
using starsky.foundation.plugins.Models;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PluginOutputParserTest
{
	private static readonly string[] BeachSunset = ["beach", "sunset"];
	private static string[] Parse(string json, PluginLimits? limits = null)
	{
		return PluginOutputParser.ParseTags(Encoding.UTF8.GetBytes(json),
			limits ?? PluginTestHelper.Limits());
	}

	private static void AssertInvalid(string json, PluginLimits? limits = null)
	{
		var exception = Assert.ThrowsExactly<PluginException>(() => Parse(json, limits));
		Assert.AreEqual(PluginErrorKind.InvalidOutput, exception.Kind);
	}

	[TestMethod]
	public void ParseTags_Valid_TrimsAndRemovesDuplicates()
	{
		var tags = Parse("{\"schemaVersion\":1,\"tags\":[\" beach \",\"Beach\",\"sunset\"]}");

		Assert.AreSequenceEqual(BeachSunset, tags);
	}

	[TestMethod]
	public void ParseTags_EmptyList_IsValid()
	{
		Assert.IsEmpty(Parse("{\"schemaVersion\":1,\"tags\":[]}"));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("not json")]
	[DataRow("null")]
	[DataRow("[]")]
	[DataRow("{\"tags\":[\"a\"]}")] // no schemaVersion
	[DataRow("{\"schemaVersion\":2,\"tags\":[\"a\"]}")]
	[DataRow("{\"schemaVersion\":1}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":\"a\"}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[1]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[null]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"\"]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"  \"]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"a,b\"]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"a;b\"]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"a\\nb\"]}")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"a\"],\"write\":true}")] // unknown member
	public void ParseTags_Invalid_IsRejected(string json)
	{
		AssertInvalid(json);
	}

	[TestMethod]
	public void ParseTags_TooManyTags_IsRejected()
	{
		var limits = PluginTestHelper.Limits(s => s.MaxTagsPerResult = 2);

		AssertInvalid("{\"schemaVersion\":1,\"tags\":[\"a\",\"b\",\"c\"]}", limits);
	}

	[TestMethod]
	public void ParseTags_TagTooLong_IsRejected()
	{
		var limits = PluginTestHelper.Limits(s => s.MaxTagLength = 5);

		AssertInvalid("{\"schemaVersion\":1,\"tags\":[\"abcdef\"]}", limits);
		Assert.HasCount(1,
			Parse("{\"schemaVersion\":1,\"tags\":[\"abcde\"]}", limits));
	}

	[TestMethod]
	public void ParseTags_InvalidUtf8_IsRejected()
	{
		byte[] bytes = [0xFF, 0xFE, 0x7B];

		var exception = Assert.ThrowsExactly<PluginException>(() =>
			PluginOutputParser.ParseTags(bytes, PluginTestHelper.Limits()));

		Assert.AreEqual(PluginErrorKind.InvalidOutput, exception.Kind);
		Assert.DoesNotContain("FF", exception.Message);
	}

	[TestMethod]
	public void Limits_FromSettings_AreClampedAndDefaulted()
	{
		var limits = PluginTestHelper.Limits(s =>
		{
			s.MaxExecutionMilliseconds = int.MaxValue;
			s.MaxMemoryBytes = long.MaxValue;
			s.MaxInputBytes = -5;
			s.MaxStoredResults = 0;
		});

		Assert.AreEqual(30_000, limits.MaxExecutionMilliseconds);
		Assert.AreEqual(256L * 1024 * 1024, limits.MaxMemoryBytes);
		Assert.AreEqual(16 * 1024, limits.MaxInputBytes);
		Assert.AreEqual(1_000, limits.MaxStoredResults);
		Assert.IsTrue(new[] { limits.MaxFuel }.All(f => f > 0));
	}
}
