using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Data;
using starsky.foundation.database.Models;
using starsky.foundation.database.Query;
using starsky.foundation.metaupdate.Services;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.readmeta.Services;
using starsky.foundation.storage.Storage;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.metaupdate.Services;

[TestClass]
public sealed class MetaUpdateServiceTest
{
	private readonly AppSettings _appSettings;
	private readonly FakeExifTool _exifTool;
	private readonly FakeIStorage _iStorageFake;
	private readonly IMemoryCache _memoryCache;
	private readonly Query _query;

	public MetaUpdateServiceTest()
	{
		var provider = new ServiceCollection()
			.AddMemoryCache()
			.BuildServiceProvider();
		_memoryCache = provider.GetRequiredService<IMemoryCache>();

		var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
		builder.UseInMemoryDatabase(nameof(MetaUpdateService));
		var options = builder.Options;
		var dbContext = new ApplicationDbContext(options);
		_query = new Query(dbContext, new AppSettings(), null!, new FakeIWebLogger(),
			_memoryCache);

		_appSettings = new AppSettings();

		_iStorageFake = new FakeIStorage(["/"],
			["/test.jpg", "_exampleHash", "/test_default.jpg"],
			new List<byte[]> { CreateAnImageNoExif.Bytes.ToArray() });

		_exifTool = new FakeExifTool(_iStorageFake, _appSettings);
	}


	private MetaUpdateService CreateService()
	{
		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings, new FakeIWebLogger(),
			_memoryCache);
		return new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());
	}

	[TestMethod]
	public async Task EnsureInstanceIdAsync_Missing_GeneratesAndAddsToList()
	{
		var item = new FileIndexItem("/test.jpg");
		var input = new List<string> { "tags" };

		var result = await CreateService().EnsureInstanceIdAsync(item, input);

		Assert.StartsWith("xmp.iid:", item.InstanceId!);
		CollectionAssert.AreEqual(new List<string> { "tags", "instanceid" }, result);
		// input list is not changed
		Assert.HasCount(1, input);
	}

	[TestMethod]
	public async Task EnsureInstanceIdAsync_Existing_NotChanged()
	{
		var item = new FileIndexItem("/test.jpg") { InstanceId = "xmp.iid:existing" };
		var input = new List<string> { "tags" };

		var result = await CreateService().EnsureInstanceIdAsync(item, input);

		Assert.AreEqual("xmp.iid:existing", item.InstanceId);
		CollectionAssert.AreEqual(new List<string> { "tags" }, result);
	}

	[TestMethod]
	public async Task UpdateService_Update_AddsInstanceIdToExifToolCommand()
	{
		var fileIndexResultsList = new List<FileIndexItem>
		{
			new("/test_default.jpg") { Status = FileIndexItem.ExifStatus.Ok }
		};
		var changed = new Dictionary<string, List<string>>
		{
			{ "/test_default.jpg", [nameof(FileIndexItem.Tags).ToLowerInvariant()] }
		};

		await CreateService().UpdateAsync(changed, fileIndexResultsList, null, false, false, 0);

		Assert.StartsWith("xmp.iid:", fileIndexResultsList[0].InstanceId!);
	}

	[TestMethod]
	public async Task UpdateService_Update_defaultTest()
	{
		var item0 = await _query.AddItemAsync(new FileIndexItem
		{
			Status = FileIndexItem.ExifStatus.Ok,
			Tags = "thisKeywordHasChanged",
			FileName = "test_default.jpg",
			Description = "noChanges",
			ParentDirectory = "/"
		});

		var changedFileIndexItemName = new Dictionary<string, List<string>>
		{
			{ "/test_default.jpg", [nameof(FileIndexItem.Tags)] }
		};

		var fileIndexResultsList = new List<FileIndexItem>
		{
			new()
			{
				Status = FileIndexItem.ExifStatus.Ok,
				Tags = "initial tags (from database)",
				FileName = "test_default.jpg",
				ParentDirectory = "/",
				Description = "keep"
			}
		};

		var updateItem = new FileIndexItem
		{
			Status = FileIndexItem.ExifStatus.Ok,
			Tags = "only used when Caching is disabled",
			FileName = "test_default.jpg",
			Description = "noChanges",
			ParentDirectory = "/"
		};

		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings, new FakeIWebLogger(),
			_memoryCache);
		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await service.UpdateAsync(changedFileIndexItemName, fileIndexResultsList, updateItem,
			false, false, 0);

		// check for item (Referenced)
		Assert.AreEqual("thisKeywordHasChanged", item0.Tags);
		// db
		Assert.AreEqual("thisKeywordHasChanged",
			_query.SingleItem("/test_default.jpg")!.FileIndexItem!.Tags);

		Assert.AreEqual("noChanges",
			_query.SingleItem("/test_default.jpg")!.FileIndexItem!.Description);

		await _query.RemoveItemAsync(item0);
	}

	[TestMethod]
	public async Task UpdateService_Update_toDelete()
	{
		var query = new FakeIQuery();
		await query.AddItemAsync(new FileIndexItem
		{
			Status = FileIndexItem.ExifStatus.Ok,
			Tags = "",
			FileName = "test_delete.jpg",
			Description = "noChanges",
			ParentDirectory = "/delete",
			Id = 9
		});

		var item0 = await query.GetObjectByFilePathAsync("/delete/test_delete.jpg");
		item0!.Tags = TrashKeyword.TrashKeywordString;

		var changedFileIndexItemName = new Dictionary<string, List<string>>
		{
			{ "/delete/test_delete.jpg", [nameof(FileIndexItem.Tags)] }
		};

		var fileIndexResultsList = new List<FileIndexItem> { item0 };

		var readMeta = new FakeReadMetaSubPathStorage();
		var service = new MetaUpdateService(query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await service.UpdateAsync(changedFileIndexItemName, fileIndexResultsList, null!, false,
			false, 0);

		// Deleted status is done in the Preflight stage
		Assert.AreEqual(FileIndexItem.ExifStatus.Ok, fileIndexResultsList[0].Status);

		// db
		Assert.AreEqual(TrashKeyword.TrashKeywordString,
			( await query.GetObjectByFilePathAsync("/delete/test_delete.jpg") )!.Tags);

		Assert.AreEqual("noChanges",
			( await query.GetObjectByFilePathAsync("/delete/test_delete.jpg") )!.Description);

		await query.RemoveItemAsync(item0);
	}


	[TestMethod]
	public async Task UpdateService_Update_NoChangedFileIndexItemName_AndHasChanged()
	{
		var databaseItem = await _query.AddItemAsync(new FileIndexItem
		{
			Status = FileIndexItem.ExifStatus.Ok,
			Tags = "databaseItem",
			FileName = "test.jpg",
			ParentDirectory = "/",
			IsDirectory = false
		});

		var fileIndexResultsList = new List<FileIndexItem>
		{
			new()
			{
				Status = FileIndexItem.ExifStatus.Ok,
				Tags = "initial tags (from database)",
				FileName = "test.jpg",
				ParentDirectory = "/",
				Description = "keep",
				IsDirectory = false
			}
		};

		var toUpdateItem = new FileIndexItem
		{
			Status = FileIndexItem.ExifStatus.Ok,
			Tags = "databaseItem",
			FileName = "test.jpg",
			ParentDirectory = "/",
			IsDirectory = false
		};

		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings,
			new FakeIWebLogger(),
			_memoryCache);
		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await service.UpdateAsync(null, fileIndexResultsList,
			toUpdateItem, false, false, 0);
		// Second one is null

		Assert.IsNotNull(_query.SingleItem("/test.jpg"));
		Assert.IsNotNull(_query.SingleItem("/test.jpg")!.FileIndexItem);
		Assert.IsNotNull(_query.SingleItem("/test.jpg")!.FileIndexItem!.Tags);

		// check for item (Referenced)
		Assert.AreEqual("databaseItem", toUpdateItem.Tags);
		// db
		Assert.AreEqual("databaseItem", _query.SingleItem("/test.jpg")!.FileIndexItem!.Tags);

		await _query.RemoveItemAsync(databaseItem);
	}

	[TestMethod]
	public async Task Update_Write_GPX()
	{
		var changedFileIndexItemName =
			new Dictionary<string, List<string>> { { "/test.gpx", ["Tags"] } };

		await _iStorageFake.WriteStreamAsync(new MemoryStream([.. CreateAnGpx.Bytes]),
			"/test.gpx");
		var updateItem = new FileIndexItem("/test.gpx")
		{
			Tags = "test",
			Status = FileIndexItem.ExifStatus.Ok
		};

		var query = new FakeIQuery();
		await query.AddItemAsync(updateItem);

		var fileIndexResultsList = new List<FileIndexItem> { updateItem };

		var readMeta = new FakeReadMetaSubPathStorage();
		var service = new MetaUpdateService(query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await service.UpdateAsync(changedFileIndexItemName, fileIndexResultsList,
			updateItem, false, false, 0);

		Assert.IsTrue(_iStorageFake.ExistFile("/.starsky.test.gpx.json"));
	}

	[TestMethod]
	public async Task Update_Exception_MissingInList()
	{
		var changedFileIndexItemName = new Dictionary<string, List<string>>();
		var fileIndexResultList = new List<FileIndexItem>
		{
			new("/test.jpg") { Status = FileIndexItem.ExifStatus.Ok }
		};

		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings,
			new FakeIWebLogger(),
			_memoryCache);
		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await service.UpdateAsync(
			changedFileIndexItemName, fileIndexResultList,
			null!, false, false, 0));
	}

	[TestMethod]
	public async Task UpdateRotate()
	{
		var changedFileIndexItemName =
			new Dictionary<string, List<string>>
			{
				{ "/test.jpg", ["orientation"] }
			};
		await _iStorageFake.WriteStreamAsync(new MemoryStream([.. CreateAnImage.Bytes]),
			"/test.jpg");
		var updateItem = new FileIndexItem("/test.jpg")
		{
			Orientation = ImageRotation.Rotation.Horizontal,
			Status = FileIndexItem.ExifStatus.Ok,
			FileHash = "test"
		};

		var query = new FakeIQuery();
		await query.AddItemAsync(updateItem);

		var fileIndexResultsList = new List<FileIndexItem> { updateItem };

		var readMeta = new FakeReadMetaSubPathStorage();
		var service = new MetaUpdateService(query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await service
			.UpdateAsync(changedFileIndexItemName, fileIndexResultsList, updateItem, false,
				false, 1);

		// so there is something changed
		Assert.AreNotEqual("test", updateItem.FileHash);

		await _query.RemoveItemAsync(updateItem);
	}

	[TestMethod]
	public async Task ApplyOrGenerateUpdatedFileHash_Should_Update_WhenNotNull()
	{
		var detailView = new DetailView { FileIndexItem = new FileIndexItem("/test.jpg") };

		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings,
			new FakeIWebLogger(),
			_memoryCache);
		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		await service.ApplyOrGenerateUpdatedFileHash([],
			detailView.FileIndexItem);

		Assert.IsNotNull(detailView.FileIndexItem.FileHash);
	}

	[TestMethod]
	public async Task RotationThumbnailExecute_Rotation0_soSkip()
	{
		var thumbnailService =
			new FakeIThumbnailService(
				new FakeSelectorStorage(_iStorageFake));
		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings,
			new FakeIWebLogger(),
			_memoryCache);
		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta, thumbnailService,
			new FakeIThumbnailQuery(), new AppSettings());

		await service.RotationThumbnailExecute(0, new FileIndexItem("/test.jpg"));

		Assert.IsEmpty(thumbnailService.InputsRotate);
	}

	[TestMethod]
	public async Task RotationThumbnailExecute2()
	{
		var thumbnailService =
			new FakeIThumbnailService(
				new FakeSelectorStorage(_iStorageFake));
		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings,
			new FakeIWebLogger(),
			_memoryCache);

		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta, thumbnailService,
			new FakeIThumbnailQuery(), new AppSettings());

		await service.RotationThumbnailExecute(1, new FileIndexItem("/test.jpg"));

		Assert.HasCount(ThumbnailNameHelper.AllThumbnailSizes.Length,
			thumbnailService.InputsRotate);

		Assert.IsTrue(thumbnailService.InputsRotate.Exists(p => p.Item3 ==
																ThumbnailNameHelper.GetSize(
																	ThumbnailSize.Small)));
		Assert.IsTrue(thumbnailService.InputsRotate.Exists(p => p.Item3 ==
																ThumbnailNameHelper.GetSize(
																	ThumbnailSize.TinyMeta)));
		Assert.IsTrue(thumbnailService.InputsRotate.Exists(p => p.Item3 ==
																ThumbnailNameHelper.GetSize(
																	ThumbnailSize.Large)));
		Assert.IsTrue(thumbnailService.InputsRotate.Exists(p => p.Item3 ==
																ThumbnailNameHelper.GetSize(
																	ThumbnailSize.ExtraLarge)));
	}

	[TestMethod]
	[DataRow(FileIndexItem.ExifStatus.Ok)]
	[DataRow(FileIndexItem.ExifStatus.Deleted)]
	[DataRow(FileIndexItem.ExifStatus.OkAndSame)]
	[DataRow(FileIndexItem.ExifStatus.Default)]
	[DataRow(FileIndexItem.ExifStatus.DeletedAndSame)]
	[DataRow(FileIndexItem.ExifStatus.NotFoundNotInIndex)] // negative test
	[DataRow(FileIndexItem.ExifStatus.NotFoundSourceMissing)] // negative test
	[DataRow(FileIndexItem.ExifStatus.OperationNotSupported)] // negative test
	[DataRow(FileIndexItem.ExifStatus.ReadOnly)] // negative test
	[DataRow(FileIndexItem.ExifStatus.Unauthorized)] // negative test
	public async Task UpdateAsync_StatusTheory(FileIndexItem.ExifStatus status)
	{
		var item0 = await _query.AddItemAsync(new FileIndexItem
		{
			Status = status,
			Tags = "thisKeywordHasChanged",
			FileName = "test_default.jpg",
			Description = "noChanges",
			ParentDirectory = "/"
		});

		var changedFileIndexItemName = new Dictionary<string, List<string>>
		{
			{ "/test_default.jpg", [nameof(FileIndexItem.Tags)] }
		};

		var fileIndexResultsList = new List<FileIndexItem>
		{
			new()
			{
				Status = status,
				Tags = "initial tags (from database)",
				FileName = "test_default.jpg",
				ParentDirectory = "/",
				Description = "keep"
			}
		};

		var updateItem = new FileIndexItem
		{
			Status = status,
			Tags = "only used when Caching is disabled",
			FileName = "test_default.jpg",
			Description = "noChanges",
			ParentDirectory = "/"
		};

		var readMeta = new ReadMetaSubPathStorage(
			new FakeSelectorStorage(_iStorageFake), _appSettings, new FakeIWebLogger(),
			_memoryCache);
		var service = new MetaUpdateService(_query, _exifTool,
			new FakeSelectorStorage(_iStorageFake), new FakeMetaPreflight(),
			new FakeIWebLogger(), readMeta,
			new FakeIThumbnailService(new FakeSelectorStorage(_iStorageFake)),
			new FakeIThumbnailQuery(), new AppSettings());

		var result = await service.UpdateAsync(changedFileIndexItemName, fileIndexResultsList,
			updateItem,
			false, false, 0);

		if ( status is FileIndexItem.ExifStatus.NotFoundNotInIndex
			or FileIndexItem.ExifStatus.NotFoundSourceMissing
			or FileIndexItem.ExifStatus.OperationNotSupported
			or FileIndexItem.ExifStatus.ReadOnly
			or FileIndexItem.ExifStatus.Unauthorized )
		{
			Assert.DoesNotContain(p
				=> p.Status is FileIndexItem.ExifStatus.NotFoundNotInIndex or
					FileIndexItem.ExifStatus.NotFoundSourceMissing or
					FileIndexItem.ExifStatus.OperationNotSupported or
					FileIndexItem.ExifStatus.ReadOnly or
					FileIndexItem.ExifStatus.Unauthorized, result);
		}
		else
		{
			// check for item (Referenced)
			Assert.AreEqual("thisKeywordHasChanged", item0.Tags);
			// db
			Assert.AreEqual("thisKeywordHasChanged",
				_query.SingleItem("/test_default.jpg")!.FileIndexItem!.Tags);

			Assert.AreEqual("noChanges",
				_query.SingleItem("/test_default.jpg")!.FileIndexItem!.Description);
			Assert.Contains(i => i.Status == status, result);
		}

		await _query.RemoveItemAsync(item0);
	}
}
