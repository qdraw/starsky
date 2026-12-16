using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Helpers;
using starsky.foundation.plugins.Models;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PluginManifestParserTest
{
	private static readonly byte[] WasmBytes = [0, 1, 2];
	[TestMethod]
	public void Parse_Valid()
	{
		var (manifest, errors) = PluginManifestParser.Parse(PluginTestHelper.ManifestJson());

		Assert.IsEmpty(errors);
		Assert.IsNotNull(manifest);
		Assert.AreEqual("test-plugin", manifest.Id);
		Assert.AreEqual("1.0.0", manifest.Version);
		Assert.AreEqual("plugin.wasm", manifest.Wasm);
		Assert.AreEqual(PluginConstants.EventPhotoImportedV1, manifest.Event);
		Assert.AreEqual("suggest_tags", manifest.Method);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("not json")]
	[DataRow("[]")]
	[DataRow("{}")]
	public void Parse_EmptyOrBroken_IsRejected(string? json)
	{
		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}

	[TestMethod]
	[DataRow("id", "Upper-Case")]
	[DataRow("id", "")]
	[DataRow("id", "../escape")]
	[DataRow("id", "has space")]
	[DataRow("version", "1")]
	[DataRow("version", "latest")]
	[DataRow("wasm", "../plugin.wasm")]
	[DataRow("wasm", "sub/plugin.wasm")]
	[DataRow("wasm", "sub\\plugin.wasm")]
	[DataRow("wasm", "/etc/passwd.wasm")]
	[DataRow("wasm", "plugin.txt")]
	[DataRow("wasm", "C:plugin.wasm")]
	[DataRow("event", "photo.deleted.v1")]
	[DataRow("event", "")]
	[DataRow("method", "bad name")]
	[DataRow("method", "")]
	[DataRow("method", "alloc")]
	[DataRow("method", "memory")]
	public void Parse_InvalidField_IsRejected(string field, string value)
	{
		var json = PluginTestHelper.ManifestJson(
			id: field == "id" ? value : "test-plugin",
			version: field == "version" ? value : "1.0.0",
			wasm: field == "wasm" ? value.Replace("\\", "\\\\") : "plugin.wasm",
			eventName: field == "event" ? value : PluginConstants.EventPhotoImportedV1,
			method: field == "method" ? value : "suggest_tags");

		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}

	[TestMethod]
	public void Parse_UnknownProperty_IsRejected()
	{
		// a second binding or a typo must not be silently ignored
		var json = PluginTestHelper.ManifestJson()
			.Replace("\"method\"", "\"extraEvent\":\"x\",\"method\"");

		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}

	[TestMethod]
	public void Parse_WrongSchemaVersion_IsRejected()
	{
		var json = PluginTestHelper.ManifestJson().Replace("\"schemaVersion\":1",
			"\"schemaVersion\":2");

		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsNull(manifest);
		Assert.IsTrue(errors.Exists(e => e.Contains("schemaVersion")));
	}

	[TestMethod]
	public void Parse_TooLarge_IsRejected()
	{
		var json = PluginTestHelper.ManifestJson() + new string(' ',
			PluginConstants.MaxManifestBytes);

		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}

	[TestMethod]
	public void Load_Valid_ReturnsWasmBytes()
	{
		var path = PluginTestHelper.WritePlugin(null, [0, 1, 2]);
		try
		{
			var (manifest, wasm, errors) = PluginManifestParser.Load(path, 1024);

			Assert.IsNotNull(manifest);
			Assert.AreSequenceEqual(WasmBytes, wasm);
			Assert.IsEmpty(errors);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_RelativePath_IsRejected()
	{
		var (manifest, _, errors) = PluginManifestParser.Load("plugin.json", 1024);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}

	[TestMethod]
	public void Load_ManifestMissing_IsRejected()
	{
		var path = Path.Combine(Path.GetTempPath(), "does-not-exist-" + System.Guid.NewGuid(),
			"plugin.json");

		var (manifest, _, errors) = PluginManifestParser.Load(path, 1024);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}

	[TestMethod]
	public void Load_WasmMissing_IsRejected()
	{
		var path = PluginTestHelper.WritePlugin(null, null);
		try
		{
			var (manifest, wasm, errors) = PluginManifestParser.Load(path, 1024);

			Assert.IsNull(manifest);
			Assert.IsNull(wasm);
			Assert.IsTrue(errors.Exists(e => e.Contains("wasm file does not exist")));
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_WasmTooLarge_IsRejected()
	{
		var path = PluginTestHelper.WritePlugin(null, new byte[2048]);
		try
		{
			var (manifest, _, errors) = PluginManifestParser.Load(path, 1024);

			Assert.IsNull(manifest);
			Assert.IsTrue(errors.Exists(e => e.Contains("larger")));
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_WasmIsSymlink_IsRejected()
	{
		var path = PluginTestHelper.WritePlugin(null, null);
		var outside = Path.Combine(Path.GetTempPath(), "outside-" + System.Guid.NewGuid() + ".wasm");
		File.WriteAllBytes(outside, [0, 1]);
		try
		{
			var linkCreated = true;
			try
			{
				File.CreateSymbolicLink(Path.Combine(Path.GetDirectoryName(path)!, "plugin.wasm"),
					outside);
			}
			catch ( IOException )
			{
				linkCreated = false;
			}

			if ( !linkCreated )
			{
				Assert.Inconclusive("symbolic links are not allowed on this machine");
			}

			var (manifest, _, errors) = PluginManifestParser.Load(path, 1024);

			Assert.IsNull(manifest);
			Assert.IsTrue(errors.Exists(e => e.Contains("link")));
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
			File.Delete(outside);
		}
	}

	[TestMethod]
	public void Parse_WithoutCapabilities_HasNone()
	{
		var (manifest, _) = PluginManifestParser.Parse(PluginTestHelper.ManifestJson());

		Assert.IsNotNull(manifest);
		Assert.IsEmpty(manifest.Capabilities!);
	}

	[TestMethod]
	public void Parse_ValidCapabilities()
	{
		var json = PluginTestHelper.ManifestJson()
			.Replace("}", ",\"capabilities\":[\"http.get\",\"log\"]}");

		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsEmpty(errors);
		Assert.IsNotNull(manifest);
		Assert.HasCount(2, manifest.Capabilities!);
	}

	[TestMethod]
	[DataRow("null")]
	[DataRow("[\"Http.Get\"]")]
	[DataRow("[\"../x\"]")]
	[DataRow("[\"\"]")]
	[DataRow("[null]")]
	[DataRow("[\"log\",\"log\"]")]
	[DataRow("[\"a\",\"b\",\"c\",\"d\",\"e\",\"f\",\"g\",\"h\",\"i\",\"j\",\"k\",\"l\",\"m\",\"n\",\"o\",\"p\",\"q\"]")]
	public void Parse_InvalidCapabilities_IsRejected(string capabilities)
	{
		var json = PluginTestHelper.ManifestJson()
			.Replace("}", $",\"capabilities\":{capabilities}}}");

		var (manifest, errors) = PluginManifestParser.Parse(json);

		Assert.IsNull(manifest);
		Assert.IsNotEmpty(errors);
	}
}
