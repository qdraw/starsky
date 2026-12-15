using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Models;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;
using starsky.foundation.worker.Interfaces;
using starsky.foundation.worker.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PluginEventPublisherTest
{
	private static FileIndexItem Photo()
	{
		return new FileIndexItem("/2024/photo.jpg")
		{
			FileHash = "HASH1",
			Tags = "beach, sea",
			Description = "a day at the beach",
			Latitude = 52.1,
			Longitude = 4.3,
			ImageWidth = 10,
			ImageHeight = 20,
			MakeModel = "Sony|A7",
			DateTime = new DateTime(2024, 5, 1, 10, 0, 0)
		};
	}

	[TestMethod]
	public async Task Publish_PluginsDisabled_QueuesNothing()
	{
		var queue = new FakeIUpdateBackgroundTaskQueue();
		var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(false));

		await new PluginEventPublisher(registry, queue, new FakeIWebLogger())
			.PublishPhotoImportedAsync(Photo());

		Assert.IsFalse(queue.QueueBackgroundWorkItemCalled);
	}

	[TestMethod]
	public async Task Publish_RegistryNeverLoaded_QueuesNothing()
	{
		// what happens in the CLI hosts: nobody called Load
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			var queue = new FakeIUpdateBackgroundTaskQueue();
			var registry = new PluginRegistry(PluginTestHelper.Settings(true, path),
				new FakeIWebLogger());

			await new PluginEventPublisher(registry, queue, new FakeIWebLogger())
				.PublishPhotoImportedAsync(Photo());

			Assert.IsFalse(queue.QueueBackgroundWorkItemCalled);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Publish_Enabled_QueuesVersionedEvent()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));
			var queue = new FakeIUpdateBackgroundTaskQueue();

			await new PluginEventPublisher(registry, queue, new FakeIWebLogger())
				.PublishPhotoImportedAsync(Photo());

			var job = queue.LastQueuedJob!;
			Assert.AreEqual(PluginConstants.PhotoImportedJobType, job.JobType);
			var json = JsonDocument.Parse(job.PayloadJson!).RootElement;
			Assert.AreEqual(1, json.GetProperty("schemaVersion").GetInt32());
			Assert.AreEqual("photo.imported.v1", json.GetProperty("event").GetString());
			var photo = json.GetProperty("photo");
			Assert.AreEqual("HASH1", photo.GetProperty("fileHash").GetString());
			Assert.AreEqual("/2024/photo.jpg", photo.GetProperty("filePath").GetString());
			Assert.AreEqual("a day at the beach", photo.GetProperty("description").GetString());
			Assert.AreEqual("Sony", photo.GetProperty("make").GetString());
			Assert.AreEqual(2, photo.GetProperty("tags").GetArrayLength());
			Assert.AreEqual(10, photo.GetProperty("imageWidth").GetInt32());
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public void CreateEvent_DoesNotContainLocation()
	{
		var json = JsonSerializer.Serialize(PluginEventPublisher.CreateEvent(Photo()),
			PluginEventPublisher.JsonOptions);

		Assert.IsFalse(json.Contains("atitude", StringComparison.OrdinalIgnoreCase));
		Assert.IsFalse(json.Contains("ongitude", StringComparison.OrdinalIgnoreCase));
		Assert.IsFalse(json.Contains("52.1"));
	}

	[TestMethod]
	public void CreateEvent_LongDescriptionAndManyTags_AreTruncated()
	{
		var item = Photo();
		item.Description = new string('x', 5000);
		item.Tags = string.Join(",", Enumerable.Range(0, 500).Select(i => $"t{i}"));

		var photoEvent = PluginEventPublisher.CreateEvent(item);

		Assert.AreEqual(1000, photoEvent.Photo.Description.Length);
		Assert.AreEqual(100, photoEvent.Photo.Tags.Length);
	}

	[TestMethod]
	public async Task Publish_ItemWithoutHash_QueuesNothing()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));
			var queue = new FakeIUpdateBackgroundTaskQueue();
			var item = Photo();
			item.FileHash = string.Empty;
			var publisher = new PluginEventPublisher(registry, queue, new FakeIWebLogger());

			await publisher.PublishPhotoImportedAsync(item);
			await publisher.PublishPhotoImportedAsync(null);

			Assert.IsFalse(queue.QueueBackgroundWorkItemCalled);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	[TestMethod]
	public async Task Publish_QueueThrows_IsSwallowedAndLogged()
	{
		var path = PluginTestHelper.WritePlugin(null, PluginTestHelper.Compile(PluginTestHelper.Wat()));
		try
		{
			using var registry = PluginTestHelper.Registry(PluginTestHelper.Settings(true, path));
			var logger = new FakeIWebLogger();

			await new PluginEventPublisher(registry, new ThrowingQueue(), logger)
				.PublishPhotoImportedAsync(Photo());

			Assert.IsNotEmpty(logger.TrackedExceptions);
		}
		finally
		{
			PluginTestHelper.Cleanup(path);
		}
	}

	private sealed class ThrowingQueue : IUpdateBackgroundTaskQueue
	{
		public int Count()
		{
			return 0;
		}

		public ValueTask QueueJobAsync(BackgroundTaskQueueJob job)
		{
			throw new InvalidOperationException("queue is broken");
		}

		public ValueTask<BackgroundTaskQueueJob> DequeueJobAsync(
			System.Threading.CancellationToken cancellationToken)
		{
			throw new NotSupportedException();
		}
	}
}
