using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PhotoImportedPluginJobHandlerTest
{
	private static readonly string[] BeachSunset = ["beach", "sunset"];
	private static readonly string[] PhotoPaths = ["/2024/photo.jpg"];
	// MSTest creates a new instance per test
	private FakeIMetaUpdateRunner _runner = new();

	private (PhotoImportedPluginJobHandler Handler, PluginSuggestionStore Store,
		PluginRegistry Registry, FakeIWebLogger Logger, string Path, FakeIQuery Query) Create(
			string wat, Action<AppSettingsPluginsModel>? change = null,
			FileIndexItem? photo = null)
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(wat));
		var settings = PluginTestHelper.Settings(true, change, path);
		var logger = new FakeIWebLogger();
		var registry = PluginTestHelper.Registry(settings, logger);
		var store = new PluginSuggestionStore(settings);
		var item = photo ?? new FileIndexItem("/2024/photo.jpg") { FileHash = "HASH1" };
		item.Status = FileIndexItem.ExifStatus.Ok;
		var query = new FakeIQuery([item]);
		_runner = new FakeIMetaUpdateRunner([item]);
		return ( new PhotoImportedPluginJobHandler(registry, query, _runner, settings, store,
			logger), store,
			registry, logger, path, query );
	}

	[TestMethod]
	public async Task Execute_Success_StoresSuggestedTags()
	{
		var (handler, store, registry, _, path, _) = Create(PluginTestHelper.Wat());
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var result = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(PluginRunStatus.Succeeded, result.Status);
			Assert.AreEqual("test-plugin", result.PluginId);
			Assert.AreSequenceEqual(BeachSunset, result.Tags);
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
		var (handler, _, registry, _, path, _) = Create(PluginTestHelper.Wat());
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
		var (handler, store, registry, logger, path, _) = Create(PluginTestHelper.Wat());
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
		var (handler, store, registry, logger, path, _) =
			Create(PluginTestHelper.Wat(methodBody: "unreachable"));
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var result = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(PluginRunStatus.Failed, result.Status);
			Assert.AreEqual("trap", result.ErrorCode);
			Assert.IsEmpty(result.Tags);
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
		var (handler, store, registry, _, path, _) = Create(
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
		var (handler, store, registry, _, path, _) = Create(PluginTestHelper.Wat(output));
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var result = store.GetByFilePath("/2024/photo.jpg").Single();
			Assert.AreEqual(PluginRunStatus.Failed, result.Status);
			Assert.AreEqual(expectedCode, result.ErrorCode);
			Assert.IsEmpty(result.Tags);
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
		var (handler, store, registry, _, path, _) = Create(PluginTestHelper.Wat(),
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
		var (handler, store, registry, _, path, _) = Create(PluginTestHelper.Wat(),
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
		var (handler, store, registry, logger, path, _) = Create(PluginTestHelper.Wat());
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

			await new PhotoImportedPluginJobHandler(registry, new FakeIQuery([
				new FileIndexItem("/2024/photo.jpg") { FileHash = "HASH1" }
			]), new FakeIMetaUpdateRunner(), settings, store, logger).ExecuteAsync(
				PluginTestHelper.EventJson(), CancellationToken.None);

			var results = store.GetByFilePath("/2024/photo.jpg");
			Assert.HasCount(2, results);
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
		var (handler, _, registry, _, path, _) = Create(PluginTestHelper.Wat());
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

	[TestMethod]
	public async Task Execute_Success_WritesSuggestedTagsToTheIndexOnly()
	{
		var (handler, _, registry, _, path, query) = Create(PluginTestHelper.Wat(), null,
			new FileIndexItem("/2024/photo.jpg")
			{
				FileHash = "HASH1", Tags = "holiday", SuggestedTags = "old", RejectedTags = "sunset"
			});
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var item = ( await query.GetObjectByFilePathAsync("/2024/photo.jpg") )!;
			// 'sunset' was rejected by the user, so only beach is added
			Assert.AreEqual("old, beach", item.SuggestedTags);
			Assert.AreEqual("holiday", item.Tags);
			Assert.AreEqual("sunset", item.RejectedTags);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_TagAlreadyOnPhoto_IsNotSuggested()
	{
		var (handler, store, registry, _, path, query) = Create(PluginTestHelper.Wat(), null,
			new FileIndexItem("/2024/photo.jpg") { FileHash = "HASH1", Tags = "Beach, sunset" });
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var item = ( await query.GetObjectByFilePathAsync("/2024/photo.jpg") )!;
			Assert.AreEqual(string.Empty, item.SuggestedTags ?? string.Empty);
			Assert.AreEqual(PluginRunStatus.Succeeded,
				store.GetByFilePath("/2024/photo.jpg").Single().Status);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_PluginFails_IndexIsNotChanged()
	{
		var (handler, _, registry, _, path, query) =
			Create(PluginTestHelper.Wat(methodBody: "unreachable"));
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var item = ( await query.GetObjectByFilePathAsync("/2024/photo.jpg") )!;
			Assert.AreEqual(string.Empty, item.SuggestedTags ?? string.Empty);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_PhotoChangedSinceImport_NothingIsWritten()
	{
		var (handler, store, registry, _, path, query) = Create(PluginTestHelper.Wat(), null,
			new FileIndexItem("/2024/photo.jpg") { FileHash = "OTHER" });
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var item = ( await query.GetObjectByFilePathAsync("/2024/photo.jpg") )!;
			Assert.AreEqual(string.Empty, item.SuggestedTags ?? string.Empty);
			Assert.AreEqual("photo-not-found",
				store.GetByFilePath("/2024/photo.jpg").Single().ErrorCode);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_PhotoNotInIndex_IsRecordedAsFailure()
	{
		var (handler, store, registry, _, path, _) = Create(PluginTestHelper.Wat());
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(path: "/gone.jpg"),
				CancellationToken.None);

			Assert.AreEqual("photo-not-found", store.GetByFilePath("/gone.jpg").Single().ErrorCode);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_Success_AlsoWritesTagsThroughTheMetaUpdate()
	{
		var (handler, _, registry, _, path, _) = Create(PluginTestHelper.Wat(), null,
			new FileIndexItem("/2024/photo.jpg")
			{
				FileHash = "HASH1", Tags = "holiday", RejectedTags = "sunset"
			});
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			var call = _runner.Calls.Single();
			// same flow as /api/update: appended, not replaced; 'sunset' is rejected
			Assert.AreEqual("beach", call.Model.Tags);
			Assert.IsTrue(call.Append);
			Assert.IsFalse(call.Collections);
			Assert.AreSequenceEqual(PhotoPaths, call.Paths);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_WriteTagsToPhotoOff_NothingIsWrittenToTheDatabase()
	{
		var (handler, store, registry, _, path, query) = Create(PluginTestHelper.Wat(),
			s => s.WriteTagsToPhoto = false);
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			Assert.IsEmpty(_runner.Calls);
			var item = ( await query.GetObjectByFilePathAsync("/2024/photo.jpg") )!;
			Assert.AreEqual(string.Empty, item.SuggestedTags ?? string.Empty);
			Assert.AreEqual(string.Empty, item.Tags ?? string.Empty);
			// still available from memory, for the API
			Assert.AreSequenceEqual(BeachSunset,
				store.GetByFilePath("/2024/photo.jpg").Single().Tags);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_AllTagsAlreadyOnThePhoto_NoMetaUpdate()
	{
		var (handler, _, registry, _, path, _) = Create(PluginTestHelper.Wat(), null,
			new FileIndexItem("/2024/photo.jpg") { FileHash = "HASH1", Tags = "beach, sunset" });
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			Assert.IsEmpty(_runner.Calls);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Execute_PluginFails_NoTagsAreWritten()
	{
		var (handler, _, registry, _, path, _) =
			Create(PluginTestHelper.Wat(methodBody: "unreachable"));
		try
		{
			await handler.ExecuteAsync(PluginTestHelper.EventJson(), CancellationToken.None);

			Assert.IsEmpty(_runner.Calls);
		}
		finally
		{
			registry.Dispose();
			PluginTestHelper.Cleanup(path);
		}
	}
}
