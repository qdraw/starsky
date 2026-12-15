using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PluginSuggestionStoreTest
{
	private static PluginSuggestionStore Create(Action<AppSettingsPluginsModel>? change = null)
	{
		var settings = new AppSettings();
		change?.Invoke(settings.Plugins);
		return new PluginSuggestionStore(settings);
	}

	[TestMethod]
	public void CompleteAndGet_ReturnsTagsForThePath()
	{
		var store = Create();

		Assert.IsTrue(store.TryBegin("p", "1.0.0", "H1", "/a.jpg"));
		store.Complete("p", "H1", ["beach", "sea"]);

		var result = store.GetByFilePath("/a.jpg");
		Assert.AreEqual(1, result.Count);
		Assert.AreEqual(PluginRunStatus.Succeeded, result[0].Status);
		CollectionAssert.AreEqual(new[] { "beach", "sea" }, result[0].Tags);
		Assert.AreEqual("1.0.0", result[0].PluginVersion);
		Assert.AreEqual(0, store.GetByFilePath("/other.jpg").Count);
	}

	[TestMethod]
	public void TryBegin_SamePluginAndPhoto_OnlyOnce()
	{
		var store = Create();

		Assert.IsTrue(store.TryBegin("p", "1", "H1", "/a.jpg"));
		// pending
		Assert.IsFalse(store.TryBegin("p", "1", "H1", "/a.jpg"));
		store.Complete("p", "H1", []);
		// finished
		Assert.IsFalse(store.TryBegin("p", "1", "H1", "/a.jpg"));
		// other plugin or other photo is fine
		Assert.IsTrue(store.TryBegin("q", "1", "H1", "/a.jpg"));
		Assert.IsTrue(store.TryBegin("p", "1", "H2", "/b.jpg"));
	}

	[TestMethod]
	public void Fail_KeepsMarker_SoAFailingPluginIsNotRetried()
	{
		var store = Create();
		store.TryBegin("p", "1", "H1", "/a.jpg");

		store.Fail("p", "H1", "timeout");

		var result = store.GetByFilePath("/a.jpg");
		Assert.AreEqual(PluginRunStatus.Failed, result[0].Status);
		Assert.AreEqual("timeout", result[0].ErrorCode);
		Assert.AreEqual(0, result[0].Tags.Length);
		Assert.IsFalse(store.TryBegin("p", "1", "H1", "/a.jpg"));
	}

	[TestMethod]
	public void Results_ExpireAfterTheTimeToLive()
	{
		var now = new DateTime(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);
		var store = Create(s => s.ResultTimeToLiveMinutes = 10);
		store.UtcNow = () => now;
		store.TryBegin("p", "1", "H1", "/a.jpg");
		store.Complete("p", "H1", ["x"]);

		now = now.AddMinutes(9);
		Assert.AreEqual(1, store.GetByFilePath("/a.jpg").Count);

		now = now.AddMinutes(2);
		Assert.AreEqual(0, store.GetByFilePath("/a.jpg").Count);
		Assert.AreEqual(0, store.Count);
		// after expiring the same photo can be processed again
		Assert.IsTrue(store.TryBegin("p", "1", "H1", "/a.jpg"));
	}

	[TestMethod]
	public void Store_IsBounded_OldestAreEvicted()
	{
		var now = new DateTime(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);
		var store = Create(s => s.MaxStoredResults = 3);
		store.UtcNow = () => now;

		for ( var i = 0; i < 5; i++ )
		{
			now = now.AddSeconds(1);
			store.TryBegin("p", "1", $"H{i}", $"/{i}.jpg");
			store.Complete("p", $"H{i}", ["x"]);
		}

		Assert.AreEqual(3, store.Count);
		Assert.AreEqual(0, store.GetByFilePath("/0.jpg").Count);
		Assert.AreEqual(0, store.GetByFilePath("/1.jpg").Count);
		Assert.AreEqual(1, store.GetByFilePath("/4.jpg").Count);
	}

	[TestMethod]
	public void Complete_ForEvictedEntry_DoesNotResurrectIt()
	{
		var store = Create();

		store.Complete("p", "unknown", ["x"]);
		store.Fail("p", "unknown", "x");

		Assert.AreEqual(0, store.Count);
	}

	[TestMethod]
	public void NewStore_IsEmpty_MeansResultsDoNotSurviveARestart()
	{
		var first = Create();
		first.TryBegin("p", "1", "H1", "/a.jpg");
		first.Complete("p", "H1", ["x"]);

		var afterRestart = Create();

		Assert.AreEqual(0, afterRestart.Count);
		Assert.AreEqual(0, afterRestart.GetByFilePath("/a.jpg").Count);
	}
}
