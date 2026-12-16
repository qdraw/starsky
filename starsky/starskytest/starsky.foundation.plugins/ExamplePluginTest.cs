using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Helpers;

namespace starskytest.starsky.foundation.plugins;

/// <summary>
///     The plugin that is documented in documentation/docs/advanced-options/plugins.md
/// </summary>
[TestClass]
public sealed class ExamplePluginTest
{
	private static readonly string[] NeedsReview = ["needs-review"];
	private static readonly string[] AlreadyTagged = ["already-tagged"];
	private static string ExampleFolder => ExampleFolderOf("example-tagger");

	private static string ExampleFolderOf(string name)
	{
		return Path.Combine(AppContext.BaseDirectory, "plugin-examples", name);
	}

	private static string[] RunScreenshotPanorama(string fileName, int width, int height)
	{
		var manifest = Path.Combine(ExampleFolderOf("screenshot-panorama-tagger"), "plugin.json");
		using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, manifest));
		Assert.IsEmpty(registry.GetFailures(), registry.GetFailures().FirstOrDefault()?.Reason);
		var output = registry.GetPlugins()[0].Sandbox.Execute(
			Encoding.UTF8.GetBytes(PluginTestHelper.EventJson(fileName: fileName, width: width,
				height: height)), CancellationToken.None);
		return PluginOutputParser.ParseTags(output, registry.Limits);
	}

	[TestMethod]
	[DataRow("example-tagger")]
	[DataRow("screenshot-panorama-tagger")]
	public void Examples_WasmMatchesTheWatSource(string name)
	{
		var folder = ExampleFolderOf(name);
		Assert.AreSequenceEqual(
			PluginTestHelper.Compile(File.ReadAllText(Path.Combine(folder, "plugin.wat"))),
			File.ReadAllBytes(Path.Combine(folder, "plugin.wasm")));
	}

	[TestMethod]
	[DataRow("IMG_0001.jpg", 4000, 3000, new string[0])]
	[DataRow("Screenshot 2025-01-01 at 10.00.00.png", 1170, 2532, new[] { "screenshot" })]
	[DataRow("my_SCREENSHOT.png", 100, 100, new[] { "screenshot" })]
	[DataRow("screenshot", 1, 1, new[] { "screenshot" })]
	[DataRow("IMG_0002.jpg", 10000, 3000, new[] { "panorama" })]
	[DataRow("IMG_0003.jpg", 10000, 4000, new[] { "panorama" })]
	[DataRow("IMG_0004.jpg", 9999, 4000, new string[0])]
	[DataRow("IMG_0005.jpg", 3000, 10000, new string[0])]
	[DataRow("IMG_0006.jpg", 0, 0, new string[0])]
	[DataRow("screenshots-pano.png", 8000, 1000, new[] { "screenshot", "panorama" })]
	public void ScreenshotPanorama_SuggestsTags(string fileName, int width, int height,
		string[] expected)
	{
		Assert.AreSequenceEqual(expected, RunScreenshotPanorama(fileName, width, height));
	}

	[TestMethod]
	public void ScreenshotPanorama_ScreenshotWordOutsideTheFileName_IsIgnored()
	{
		// the word in the path or description must not count, only in the file name
		var manifest = Path.Combine(ExampleFolderOf("screenshot-panorama-tagger"), "plugin.json");
		using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, manifest));
		var json = PluginTestHelper.EventJson(path: "/screenshots/a.jpg", fileName: "a.jpg");

		var output = registry.GetPlugins()[0].Sandbox.Execute(Encoding.UTF8.GetBytes(json),
			CancellationToken.None);

		Assert.IsEmpty(PluginOutputParser.ParseTags(output, registry.Limits));
	}

	[TestMethod]
	public void Example_LoadsThroughTheRegistry_AndSuggestsTags()
	{
		var manifest = Path.Combine(ExampleFolder, "plugin.json");
		using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, manifest));
		Assert.IsEmpty(registry.GetFailures(), registry.GetFailures().FirstOrDefault()?.Reason);
		var plugin = registry.GetPlugins()[0];
		Assert.AreEqual("example-tagger", plugin.Manifest.Id);

		var untagged = plugin.Sandbox.Execute(
			Encoding.UTF8.GetBytes(PluginTestHelper.EventJson(tagsJson: "[]")),
			CancellationToken.None);
		var tagged = plugin.Sandbox.Execute(
			Encoding.UTF8.GetBytes(PluginTestHelper.EventJson(tagsJson: "[\"beach\"]")),
			CancellationToken.None);

		Assert.AreSequenceEqual(NeedsReview,
			PluginOutputParser.ParseTags(untagged, registry.Limits));
		Assert.AreSequenceEqual(AlreadyTagged,
			PluginOutputParser.ParseTags(tagged, registry.Limits));
	}
}
