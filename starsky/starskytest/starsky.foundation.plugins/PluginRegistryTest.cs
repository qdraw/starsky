using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PluginRegistryTest
{
	[TestMethod]
	public void Defaults_PluginsAreDisabled()
	{
		var settings = new AppSettings();

		Assert.IsFalse(settings.Plugins.Enabled);
		Assert.IsEmpty(settings.Plugins.Items);
	}

	[TestMethod]
	public void Load_Disabled_DoesNotLoadConfiguredPlugins()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			// listed, valid, but the master switch is off
			var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(false, path));

			Assert.IsTrue(registry.IsLoaded);
			Assert.IsEmpty(registry.GetPlugins());
			Assert.IsEmpty(registry.GetFailures());
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_EntryDisabled_IsSkipped()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			var settings = PluginTestHelper.Settings(true, path);
			settings.Plugins.Items.Single().Enabled = false;

			var registry = PluginTestHelper.Registry(settings);

			Assert.IsEmpty(registry.GetPlugins());
			Assert.IsEmpty(registry.GetFailures());
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_Enabled_LoadsValidPlugin()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));

			Assert.HasCount(1, registry.GetPlugins());
			Assert.AreEqual("test-plugin", registry.GetPlugins()[0].Manifest.Id);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_CalledTwice_LoadsOnce()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));
			registry.Load();

			Assert.HasCount(1, registry.GetPlugins());
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_InvalidManifest_IsRejectedAndOtherPluginsStillLoad()
	{
		var bad = PluginTestHelper.WritePlugin("{ \"id\": \"x\" }",
			PluginTestHelper.Compile(PluginTestHelper.Wat()));
		var good = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		var logger = new FakeIWebLogger();
		try
		{
			using var registry =
				PluginTestHelper.Registry(PluginTestHelper.Settings(true, bad, good), logger);

			Assert.HasCount(1, registry.GetPlugins());
			Assert.HasCount(1, registry.GetFailures());
			Assert.AreEqual(bad, registry.GetFailures()[0].ManifestPath);
			Assert.IsNotEmpty(logger.TrackedExceptions);
		}
		finally
		{
			PluginTestHelper.Cleanup(bad, good);
		}
	}

	[TestMethod]
	public void Load_ManifestPathDoesNotExist_IsRejected()
	{
		using var registry = PluginTestHelper.Registry(
			PluginTestHelper.Settings(true, "/does/not/exist/plugin.json"));

		Assert.IsEmpty(registry.GetPlugins());
		Assert.HasCount(1, registry.GetFailures());
	}

	[TestMethod]
	public void Load_UnsupportedEvent_IsRejected()
	{
		var path = PluginTestHelper.WritePlugin(
			PluginTestHelper.ManifestJson(eventName: "photo.deleted.v1"),
			PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));

			Assert.IsEmpty(registry.GetPlugins());
			Assert.Contains("event", registry.GetFailures().Single().Reason);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_DuplicateId_SecondIsRejected()
	{
		var wasm = PluginTestHelper.Compile(PluginTestHelper.Wat());
		var a = PluginTestHelper.WritePlugin(null, wasm);
		var b = PluginTestHelper.WritePlugin(null, wasm);
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, a, b));

			Assert.HasCount(1, registry.GetPlugins());
			Assert.Contains("duplicate", registry.GetFailures().Single().Reason);
		}
		finally
		{
			PluginTestHelper.Cleanup(a, b);
		}
	}

	[TestMethod]
	public void Load_ModuleWithImports_IsRejectedWithCapabilityDenied()
	{
		var wat = PluginTestHelper.Wat(top:
			"(import \"wasi_snapshot_preview1\" \"fd_write\" (func (param i32 i32 i32 i32) (result i32)))");
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(wat));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));

			Assert.IsEmpty(registry.GetPlugins());
			Assert.Contains("capability-denied", registry.GetFailures().Single().Reason);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_RequestedCapabilityThatIsUnknown_IsRejected()
	{
		var json = PluginTestHelper.ManifestJson()
			.Replace("}", ",\"capabilities\":[\"http.get\"]}");
		var path = PluginTestHelper.WritePlugin(json,
			PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			// granting does not help: this version of Starsky has no such capability
			var settings = PluginTestHelper.Settings(true, path);
			settings.Plugins.Items[0].GrantedCapabilities = ["http.get"];
			using var registry = PluginTestHelper.Registry(settings);

			Assert.IsEmpty(registry.GetPlugins());
			Assert.Contains("unknown capability", registry.GetFailures().Single().Reason);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Load_NotAWasmFile_IsRejected()
	{
		var path = PluginTestHelper.WritePlugin(null, "this is not wasm"u8.ToArray());
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));

			Assert.IsEmpty(registry.GetPlugins());
			Assert.Contains("invalid-module", registry.GetFailures().Single().Reason);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void Dispose_ClearsPlugins()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));
			registry.Dispose();

			Assert.IsEmpty(registry.GetPlugins());
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}
}
