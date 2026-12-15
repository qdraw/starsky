using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PhotoImportedPluginJobHandlerTest
{
	private static (PhotoImportedPluginJobHandler Handler, PluginSuggestionStore Store,
		PluginRegistry Registry, FakeIWebLogger Logger, string Path) Create(string wat,
			Action<AppSettingsPluginsModel>? change = null)
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(wat));
		var settings = PluginTestHelper.Settings(true, change, path);
		var logger = new FakeIWebLogger();
		var registry = PluginTestHelper.Registry(settings, logger);
		var store = new PluginSuggestionStore(settings);
		return ( new PhotoImportedPluginJobHandler(registry, store, logger), store, registry,
			logger, path );
	}

	[TestMethod]
	public async Task Execute_Success_StoresSuggestedTags()
	{
		var (handler, store, registry, _, path) = Create(PluginTestHelper.Wat());
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var result = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(PluginRunStatus.Succeeded, result.Status);
			Assert.AreEqual("test-plugin", result.PluginId);
			CollectionAssert.AreEqual(new[] { "beach", "sunset" }, result.Tags);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void JobType_IsTheQueueJobType()
	{
		var (handler, _, registry, _, path) = Create(PluginTestHelper.Wat());
		try
		{
			Assert.AreEqual(PluginConstants.PhotoImportedJobType, handler.JobType);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_SameEventTwice_RunsThePluginOnce()
	{
		var (handler, store, registry, logger, path) = Create(PluginTestHelper.Wat());
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);
			var first = store.GetByFilePath("/2024/photo.jpg").Single();

			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var second = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(first.CreatedUtc, second.CreatedUtc);
			Assert.AreEqual(1, store.Count);
			Assert.IsTrue(logger.TrackedDebug.Exists(p => p.Item2!.Contains("already handled")));
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_PluginTraps_RecordsFailureAndDoesNotThrow()
	{
		var (handler, store, registry, logger, path) =
			Create(PluginTestHelper.Wat(methodBody: "unreachable"));
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var result = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(PluginRunStatus.Failed, result.Status);
			Assert.AreEqual("trap", result.ErrorCode);
			Assert.AreEqual(0, result.Tags.Length);
			Assert.IsNotEmpty(logger.TrackedExceptions);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_PluginTimesOut_RecordsFailure()
	{
		var (handler, store, registry, _, path) = Create(
			PluginTestHelper.Wat(methodBody: "(loop $l (br $l)) (i64.const 0)"), s =>
			{
				s.MaxFuel = ulong.MaxValue / 2;
				s.MaxExecutionMilliseconds = 150;
			});
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			Assert.AreEqual("timeout", store.GetByFilePath("/2024/photo.jpg").Single().ErrorCode);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	[DataRow("not json at all", "invalid-output")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"a,b\"]}", "invalid-output")]
	[DataRow("{\"schemaVersion\":1,\"tags\":[\"a\"],\"writeToPhoto\":true}", "invalid-output")]
	[DataRow("{\"schemaVersion\":9,\"tags\":[]}", "invalid-output")]
	public async Task Execute_InvalidOutput_IsRecordedAsFailureWithoutSuggestions(string output,
		string expectedCode)
	{
		var (handler, store, registry, _, path) = Create(PluginTestHelper.Wat(output));
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var result = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(PluginRunStatus.Failed, result.Status);
			Assert.AreEqual(expectedCode, result.ErrorCode);
			Assert.AreEqual(0, result.Tags.Length);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_OutputAboveLimit_IsRecordedAsFailure()
	{
		var (handler, store, registry, _, path) = Create(PluginTestHelper.Wat(),
			s => s.MaxOutputBytes = 10);
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			Assert.AreEqual("output-too-large",
				store.GetByFilePath("/2024/photo.jpg").Single().ErrorCode);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_InputAboveLimit_IsRecordedAsFailure()
	{
		var (handler, store, registry, _, path) = Create(PluginTestHelper.Wat(),
			s => s.MaxInputBytes = 20);
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			Assert.AreEqual("input-too-large",
				store.GetByFilePath("/2024/photo.jpg").Single().ErrorCode);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("not json")]
	[DataRow("{\"schemaVersion\":2,\"event\":\"photo.imported.v1\",\"photo\":{\"fileHash\":\"H\"}}")]
	[DataRow("{\"schemaVersion\":1,\"event\":\"photo.deleted.v1\",\"photo\":{\"fileHash\":\"H\"}}")]
	[DataRow("{\"schemaVersion\":1,\"event\":\"photo.imported.v1\",\"photo\":{}}")]
	public async Task Execute_InvalidEvent_IsIgnoredWithoutThrowing(string? payload)
	{
		var (handler, store, registry, logger, path) = Create(PluginTestHelper.Wat());
		try
		{
			await handler.ExecuteAsync(payload, CancellationToken.None);

			Assert.AreEqual(0, store.Count);
			Assert.IsNotEmpty(logger.TrackedExceptions);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_FailingPlugin_DoesNotStopOtherPlugins()
	{
		var bad = PluginTestHelper.WritePlugin(PluginTestHelper.ManifestJson(id: "a-bad"),
			PluginTestHelper.Compile(PluginTestHelper.Wat(methodBody: "unreachable")));
		var good = PluginTestHelper.WritePlugin(PluginTestHelper.ManifestJson(id: "b-good"),
			PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			var settings = PluginTestHelper.Settings(true, bad, good);
			var logger = new FakeIWebLogger();
			using var registry = PluginTestHelper.Registry(settings, logger);
			var store = new PluginSuggestionStore(settings);

			await new PhotoImportedPluginJobHandler(registry, store, logger).ExecuteAsync(
				PluginTestHelper.EventJson(), CancellationToken.None);

			var results = store.GetByFilePath("/2024/photo.jpg");
			Assert.AreEqual(2, results.Count);
			Assert.AreEqual(PluginRunStatus.Failed, results.Single(p => p.PluginId == "a-bad").Status);
			Assert.AreEqual(PluginRunStatus.Succeeded,
				results.Single(p => p.PluginId == "b-good").Status);
		}
		finally
		{
			PluginTestHelper.Cleanup(bad, good);
		}
	}

	[TestMethod]
	public async Task Execute_Cancelled_Throws()
	{
		var (handler, _, registry, _, path) = Create(PluginTestHelper.Wat());
		try
		{
			using var cancellation = new CancellationTokenSource();
			await cancellation.CancelAsync();

			await Assert.ThrowsAsync<OperationCanceledException>(() =>
				handler.ExecuteAsync(PluginTestHelper.EventJson(), cancellation.Token));
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}
}
