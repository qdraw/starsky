using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Helpers;
using starsky.foundation.plugins.Services;

namespace starskytest.starsky.foundation.plugins;

/// <summary>
///     The plugin that is documented in documentation/docs/advanced-options/plugins.md
/// </summary>
[TestClass]
public sealed class ExamplePluginTest
{
	private static string ExampleFolder =>
		Path.Combine(AppContext.BaseDirectory, "plugin-examples", "example-tagger");

	[TestMethod]
	public void Example_WasmMatchesTheWatSource()
	{
		// the checked-in binary must not drift from the readable source
		var fromWat = PluginTestHelper.Compile(
			File.ReadAllText(Path.Combine(ExampleFolder, "plugin.wat")));

		CollectionAssert.AreEqual(fromWat,
			File.ReadAllBytes(Path.Combine(ExampleFolder, "plugin.wasm")));
	}

	[TestMethod]
	public void Example_LoadsThroughTheRegistry_AndSuggestsTags()
	{
		var manifest = Path.Combine(ExampleFolder, "plugin.json");
		using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, manifest));
		Assert.AreEqual(0, registry.Failures.Count, registry.Failures.FirstOrDefault()?.Reason);
		var plugin = registry.Plugins.Single();
		Assert.AreEqual("example-tagger", plugin.Manifest.Id);

		var untagged = plugin.Sandbox.Execute(
			Encoding.UTF8.GetBytes(PluginTestHelper.EventJson(tagsJson: "[]")),
			CancellationToken.None);
		var tagged = plugin.Sandbox.Execute(
			Encoding.UTF8.GetBytes(PluginTestHelper.EventJson(tagsJson: "[\"beach\"]")),
			CancellationToken.None);

		CollectionAssert.AreEqual(new[] { "needs-review" },
			PluginOutputParser.ParseTags(untagged, registry.Limits));
		CollectionAssert.AreEqual(new[] { "already-tagged" },
			PluginOutputParser.ParseTags(tagged, registry.Limits));
	}
}
