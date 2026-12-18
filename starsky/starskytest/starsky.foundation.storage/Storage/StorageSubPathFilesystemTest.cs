using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Helpers;
using starsky.foundation.storage.Models;
using starsky.foundation.storage.Storage;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.storage.Storage;

/// <summary>
///     StorageSubPathFilesystemTest or StorageFilesystemTest
/// </summary>
[TestClass]
public sealed class StorageSubPathFilesystemTest
{
	private readonly CreateAnImage _newImage;
	private readonly StorageSubPathFilesystem _storage;
	private string _fileName;

	public StorageSubPathFilesystemTest()
	{
		_newImage = new CreateAnImage();
		_fileName = _newImage.FileName;
		var appSettings = new AppSettings { StorageFolder = _newImage.BasePath };
		_storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());
	}

	public TestContext TestContext { get; set; }

	[TestMethod]
	public void StorageFilesystem_GetAllFilesDirectoryTest()
	{
		// Assumes that
		//     ~/.nuget/packages/microsoft.testplatform.testhost/15.6.0/lib/netstandard1.5/
		// has subfolders

		// Used For subfolders
		_storage.CreateDirectory("/test");
		var filesInFolder = _storage.GetDirectoryRecursive("/").Select(p => p.Key).ToList();

		Assert.IsNotEmpty(filesInFolder);

		_storage.FolderDelete("/test");
	}

	[TestMethod]
	public void GetAllFilesInDirectory_Null_NotFound()
	{
		var result = _storage.GetAllFilesInDirectory("/not_found");
		Assert.IsEmpty(result);
	}

	[TestMethod]
	public void GetDirectories_Null_NotFound()
	{
		var result = _storage.GetDirectories("/not_found");
		Assert.IsEmpty(result);
	}

	[TestMethod]
	public void GetDirectoryRecursive_Null_NotFound()
	{
		var result = _storage.GetDirectoryRecursive("/not_found").Select(p => p.Key);
		Assert.IsEmpty(result);
	}

	[TestMethod]
	public void GetAllFilesInDirectoryRecursive()
	{
		// Setup env
		_storage.CreateDirectory("/test_GetAllFilesInDirectoryRecursive");
		_storage.CreateDirectory("/test_GetAllFilesInDirectoryRecursive/test");
		var fileAlreadyExistSubPath =
			"/test_GetAllFilesInDirectoryRecursive/test/already_09010.tmp";
		_storage.WriteStream(StringToStreamHelper.StringToStream("test"),
			fileAlreadyExistSubPath);

		var filesInFolder = _storage.GetAllFilesInDirectoryRecursive(
			"/test_GetAllFilesInDirectoryRecursive").ToList();

		Assert.IsNotEmpty(filesInFolder);
		Assert.AreEqual("/test_GetAllFilesInDirectoryRecursive/test", filesInFolder[0]);
		Assert.AreEqual("/test_GetAllFilesInDirectoryRecursive/test/already_09010.tmp",
			filesInFolder[1]);

		_storage.FolderDelete("/test_GetAllFilesInDirectoryRecursive");
	}

	[TestMethod]
	public void GetAllFilesInDirectoryRecursive_NotFound()
	{
		var filesInFolder = _storage.GetAllFilesInDirectoryRecursive(
			"/not_found").ToList();
		Assert.IsEmpty(filesInFolder);
	}

	[TestMethod]
	public void FileCopy()
	{
		const string from = "/test_file_copy.tmp";
		const string to = "/test_file_copy_2.tmp";

		_storage.WriteStream(StringToStreamHelper.StringToStream("test"),
			from);
		_storage.FileCopy(from, to);

		Assert.IsTrue(_storage.ExistFile(from));
		Assert.IsTrue(_storage.ExistFile(to));

		_storage.FileDelete(from);
		_storage.FileDelete(to);
	}

	[TestMethod]
	public void FileMove_IsMoved()
	{
		const string from = "/test_file_move.tmp";
		const string to = "/test_file_move_2.tmp";

		_storage.WriteStream(StringToStreamHelper.StringToStream("test"),
			from);
		_storage.FileMove(from, to);

		Assert.IsFalse(_storage.ExistFile(from));
		Assert.IsTrue(_storage.ExistFile(to));

		_storage.FileDelete(from);
		_storage.FileDelete(to);
	}

	[TestMethod]
	public void FolderMove()
	{
		const string from = "/test_folder_move_from";
		const string to = "/test_folder_move_to";

		_storage.CreateDirectory(from);
		if ( _storage.ExistFolder(to) )
		{
			_storage.FolderDelete(to);
		}

		_storage.FolderMove(from, to);

		if ( _storage.ExistFolder(from) )
		{
			_storage.FolderDelete(from);
		}

		Assert.IsFalse(_storage.ExistFolder(from));
		Assert.IsTrue(_storage.ExistFolder(to));

		_storage.FolderDelete(to);
	}

	[TestMethod]
	public void ExistFileNotFound()
	{
		Assert.IsFalse(_storage.ExistFile("not_found"));
	}

	[TestMethod]
	public void FolderDelete()
	{
		const string folderDeleteName = "temp_folder_delete";
		_storage.CreateDirectory($"/{folderDeleteName}");

		_storage.FolderDelete($"/{folderDeleteName}");

		Assert.IsFalse(Directory.Exists(Path.Combine(_newImage.BasePath, folderDeleteName)));
	}

	[TestMethod]
	public void SubPath_CreateDirectory_OverFile()
	{
		_storage.FolderDelete("/test2");

		_storage.WriteStream(StringToStreamHelper.StringToStream("test"), "/test2");
		Assert.IsFalse(_storage.CreateDirectory("/test2"));

		_storage.FileDelete("/test2");
	}

	[TestMethod]
	public void ReadStream_MaxLength()
	{
		var createAnImage = new CreateAnImage();
		Assert.IsNotNull(createAnImage);

		var stream = _storage.ReadStream(_newImage.DbPath, 100);
		Assert.AreEqual(100, stream.Length);

		stream.Dispose();
	}

	[TestMethod]
	public void ReadStream_NotFound()
	{
		var createAnImage = new CreateAnImage();
		Assert.IsNotNull(createAnImage);

		var stream = _storage.ReadStream("not-found", 100);
		Assert.AreEqual(0, stream.Length);

		stream.Dispose();
	}

	[TestMethod]
	public void SetLastWriteTime_Dir()
	{
		const string rootDir = "/test01012_sub";

		_storage.CreateDirectory(rootDir);

		var shouldBe = DateTime.Now.AddDays(-1);
		_storage.SetLastWriteTime(rootDir, shouldBe);

		var lastWriteTime2 = _storage.Info(rootDir).LastWriteTime;
		_storage.FolderDelete(rootDir);

		Assert.AreEqual(TruncateToSeconds(shouldBe), TruncateToSeconds(lastWriteTime2));
	}

	/// <summary>
	///     Some file systems (e.g. WSL on /mnt/c) store whole seconds only
	/// </summary>
	private static DateTime TruncateToSeconds(DateTime value)
	{
		return new DateTime(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, value.Kind);
	}

	[TestMethod]
	public void SetLastWriteTime_File()
	{
		const string tmpFile = "/test01012_sub.tmp";

		_storage.WriteStream(new MemoryStream(new byte[1]), tmpFile);

		var shouldBe = DateTime.Now.AddDays(-1);
		_storage.SetLastWriteTime(tmpFile, shouldBe);

		var lastWriteTime2 = _storage.Info(tmpFile).LastWriteTime;
		_storage.FileDelete(tmpFile);

		Assert.AreEqual(TruncateToSeconds(shouldBe), TruncateToSeconds(lastWriteTime2));
	}

	[TestMethod]
	public void IsFileReady_SubPath()
	{
		var createNewImage = new CreateAnImage();

		const string subPath = "/IsFileReady_SubPath.jpg";
		// first copy for parallel test
		_storage.FileCopy(createNewImage.DbPath, subPath);

		var stream = _storage.ReadStream(subPath);

		var result = _storage.IsFileReady(subPath);
		Assert.IsFalse(result);

		// is disposed to late (as designed)
		stream.Dispose();

		var result2 = _storage.IsFileReady(subPath);
		Assert.IsTrue(result2);

		_storage.FileDelete(subPath);
		Assert.IsFalse(_storage.ExistFile(subPath));
	}

	[TestMethod]
	public void SubPath_IsFolderOrFile_Exists()
	{
		// sometimes this test is flaky, it should have the file there
		if ( !File.Exists(new CreateAnImage().FullFilePath) )
		{
			_fileName = new CreateAnImage().FileName;
		}

		var result = _storage.IsFolderOrFile(_fileName);
		Assert.AreEqual(FolderOrFileModel.FolderOrFileTypeList.File, result);
	}

	[TestMethod]
	public void SubPath_IsFolderOrFile_NotFound()
	{
		var result = _storage.IsFolderOrFile("not-found");
		Assert.AreEqual(FolderOrFileModel.FolderOrFileTypeList.Deleted, result);
	}

	[TestMethod]
	public async Task ReadLinesAsync_ReadsAllLines()
	{
		// Arrange: create a temp file with sample lines
		var tempFile = Path.GetTempFileName();
		try
		{
			var lines = new[] { "line1", "line2", "line3" };
			await File.WriteAllLinesAsync(tempFile, lines, TestContext.CancellationToken);
			var storage = new StorageSubPathFilesystem(
				new AppSettings { StorageFolder = Path.GetDirectoryName(tempFile) ?? string.Empty },
				new FakeIWebLogger()
			);

			// Act
			var result = new List<string>();
			await foreach ( var line in storage.ReadLinesAsync(
							   Path.GetFileName(tempFile), CancellationToken.None) )
			{
				result.Add(line);
			}

			// Assert
			Assert.AreSequenceEqual(lines, result);
		}
		finally
		{
			// Cleanup
			if ( File.Exists(tempFile) )
			{
				File.Delete(tempFile);
			}
		}
	}

	[TestMethod]
	public void ReadAllLines_SubPath_ReturnsLines()
	{
		// Arrange: create a file under the storage folder used by _storage
		const string dbPath = "/test_readall.txt";
		var fullPath = Path.Combine(new CreateAnImage().BasePath, "test_readall.txt");
		var lines = new[] { "one", "two", "three" };
		File.WriteAllLines(fullPath, lines);

		try
		{
			// The storage instance in this test class uses CreateAnImage.BasePath as StorageFolder
			var result = _storage.ReadAllLines(dbPath);
			Assert.AreSequenceEqual(lines, result);
		}
		finally
		{
			try
			{
				if ( File.Exists(fullPath) )
				{
					File.Delete(fullPath);
				}
			}
			catch
			{
				// best effort cleanup
			}
		}
	}

	[TestMethod]
	public void IsFolderEmpty_EmptyFolder_ReturnsTrue()
	{
		var baseStorage = Path.Combine(Path.GetTempPath(),
			"StorageSubPathFilesystemTest_" + Guid.NewGuid());
		try
		{
			var appSettings = new AppSettings { StorageFolder = baseStorage };
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			// create a folder via storage (database style path)
			const string dbPath = "/emptyfolder";
			storage.CreateDirectory(dbPath);

			var result = storage.IsFolderEmpty(dbPath);
			Assert.IsTrue(result, "Newly created empty folder should be reported empty");
		}
		finally
		{
			try
			{
				Directory.Delete(baseStorage, true);
			}
			catch
			{
				// ignored
			}
		}
	}

	[TestMethod]
	public void IsFolderEmpty_FolderWithFile_ReturnsFalse()
	{
		var baseStorage = Path.Combine(Path.GetTempPath(),
			"StorageSubPathFilesystemTest_" + Guid.NewGuid());
		try
		{
			var appSettings = new AppSettings { StorageFolder = baseStorage };
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			const string dbPath = "/folderwithfile";
			storage.CreateDirectory(dbPath);

			// write a file into the created folder using full path
			var fullPath = appSettings.DatabasePathToFilePath(dbPath);
			var filePath = Path.Combine(fullPath, "a.txt");
			File.WriteAllText(filePath, "x");

			var result = storage.IsFolderEmpty(dbPath);
			Assert.IsFalse(result, "Folder with a file should be reported as not empty");
		}
		finally
		{
			try
			{
				Directory.Delete(baseStorage, true);
			}
			catch
			{
				// ignored
			}
		}
	}

	[TestMethod]
	public void IsFolderEmpty_NonExistent_Throws()
	{
		var baseStorage = Path.Combine(Path.GetTempPath(),
			"StorageSubPathFilesystemTest_" + Guid.NewGuid());
		try
		{
			var appSettings = new AppSettings { StorageFolder = baseStorage };
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			const string dbPath = "/doesnotexist";
			try
			{
				storage.IsFolderEmpty(dbPath);
				Assert.Fail("Expected DirectoryNotFoundException");
			}
			catch ( DirectoryNotFoundException )
			{
				// expected
			}
		}
		finally
		{
			try
			{
				Directory.Delete(baseStorage, true);
			}
			catch
			{
				// ignored
			}
		}
	}

	[TestMethod]
	public async Task IsFolderEmpty_FileAppearsBetweenChecks()
	{
		var baseStorage = Path.Combine(Path.GetTempPath(),
			"StorageSubPathFilesystemTest_" + Guid.NewGuid());
		try
		{
			var appSettings = new AppSettings { StorageFolder = baseStorage };
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			const string dbPath = "/transientfolder";
			storage.CreateDirectory(dbPath);
			var fullPath = appSettings.DatabasePathToFilePath(dbPath);
			var filePath = Path.Combine(fullPath, "latefile.txt");

			// Create a file shortly after polling starts. Await this task to surface failures.
			var writerTask = Task.Run(async () =>
			{
				await Task.Delay(20, CancellationToken.None);
				await File.WriteAllTextAsync(filePath, "x", CancellationToken.None);
			}, CancellationToken.None);

			// Poll until IsFolderEmpty returns false or timeout.
			// Keep timeout CI-safe, but much lower than before to reduce test runtime.
			var sw = Stopwatch.StartNew();
			var success = false;
			while ( sw.Elapsed < TimeSpan.FromMilliseconds(1200) )
			{
				if ( !storage.IsFolderEmpty(dbPath) )
				{
					success = true;
					break;
				}

				await Task.Delay(10, CancellationToken.None);
			}

			await writerTask;
			if ( !success )
			{
				for ( var i = 0; i < 10 && !success; i++ )
				{
					success = !storage.IsFolderEmpty(dbPath);
					if ( !success )
					{
						await Task.Delay(10, CancellationToken.None);
					}
				}
			}

			Assert.IsTrue(success, "Expected folder to become non-empty after the file is created");
		}
		finally
		{
			try
			{
				Directory.Delete(baseStorage, true);
			}
			catch
			{
				// ignored
			}
		}
	}

	[TestMethod]
	public void GetDirectoryRecursive_WithMapping_InjectsVirtualFolder()
	{
		// Arrange: mapped physical dir is a real temp dir
		var mappedPhysical = Path.Combine(Path.GetTempPath(), "starsky_test_mapped_dir_recursive");
		Directory.CreateDirectory(mappedPhysical);

		try
		{
			var appSettings = new AppSettings
			{
				StorageFolder = _newImage.BasePath,
				StorageFolderMappings = new Dictionary<string, string>
				{
					{ "/mapped2024", mappedPhysical }
				}
			};
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			var result = storage.GetDirectoryRecursive("/").Select(p => p.Key).ToList();

			Assert.Contains("/mapped2024", result);
		}
		finally
		{
			Directory.Delete(mappedPhysical, true);
		}
	}

	[TestMethod]
	public void GetDirectories_WithMapping_InjectsVirtualFolder()
	{
		var mappedPhysical = Path.Combine(Path.GetTempPath(), "starsky_test_mapped_dir_list");
		Directory.CreateDirectory(mappedPhysical);

		try
		{
			var appSettings = new AppSettings
			{
				StorageFolder = _newImage.BasePath,
				StorageFolderMappings = new Dictionary<string, string>
				{
					{ "/mapped2025", mappedPhysical }
				}
			};
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			var result = storage.GetDirectories("/").ToList();

			Assert.Contains("/mapped2025", result);
		}
		finally
		{
			Directory.Delete(mappedPhysical, true);
		}
	}

	[TestMethod]
	public void GetAllFilesInDirectoryRecursive_WithMapping_IncludesMappedFiles()
	{
		var mappedPhysical = Path.Combine(Path.GetTempPath(), "starsky_test_mapped_files");
		Directory.CreateDirectory(mappedPhysical);
		var testFile = Path.Combine(mappedPhysical, "mapped_photo.jpg");
		File.WriteAllText(testFile, "fake");

		try
		{
			var appSettings = new AppSettings
			{
				StorageFolder = _newImage.BasePath,
				StorageFolderMappings = new Dictionary<string, string>
				{
					{ "/mapped2026", mappedPhysical }
				}
			};
			var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

			var result = storage.GetAllFilesInDirectoryRecursive("/").ToList();

			Assert.Contains("/mapped2026/mapped_photo.jpg", result);
		}
		finally
		{
			Directory.Delete(mappedPhysical, true);
		}
	}

	[TestMethod]
	public void GetDirectoryRecursive_WithMapping_MissingPhysicalPath_IsSkipped()
	{
		var appSettings = new AppSettings
		{
			StorageFolder = _newImage.BasePath,
			StorageFolderMappings = new Dictionary<string, string>
			{
				{ "/missing", "/this/path/does/not/exist/anywhere" }
			}
		};
		var storage = new StorageSubPathFilesystem(appSettings, new FakeIWebLogger());

		var result = storage.GetDirectoryRecursive("/").Select(p => p.Key).ToList();

		Assert.DoesNotContain("/missing", result);
	}
}
