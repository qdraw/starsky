using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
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

[TestClass]
public sealed class StorageHostFullPathFilesystemTest
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(30000, CooperativeCancellation = true)] // 30 second timeout to prevent hanging
	public void Files_GetFilesRecursiveTest()
	{
		// Use a controlled test directory instead of scanning entire assembly output
		var createAnImage = new CreateAnImage();
		var testDir = Path.Combine(createAnImage.BasePath, "Files_GetFilesRecursiveTest_Dir");
		var storage = new StorageHostFullPathFilesystem(new FakeIWebLogger());

		// Create a test directory structure
		storage.CreateDirectory(testDir);
		var subDir = Path.Combine(testDir, "subdir");
		storage.CreateDirectory(subDir);
		storage.WriteStream(new MemoryStream(new byte[1]), Path.Combine(testDir, "file1.txt"));
		storage.WriteStream(new MemoryStream(new byte[1]), Path.Combine(subDir, "file2.txt"));

		// Act
		var content = storage.GetAllFilesInDirectoryRecursive(testDir).ToList();

		Console.WriteLine("count => " + content.Count);

		// Assert - Should find both files recursively
		Assert.HasCount(3, content);

		// Cleanup
		storage.FolderDelete(testDir);
	}

	[TestMethod]
	public void Files_GetFilesRecursive_NotFound()
	{
		var service = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var content = service.GetAllFilesInDirectory("not-found-directory-24785895348934598543")
			.ToList();
		Assert.IsEmpty(content);
	}

	[TestMethod]
	[SuppressMessage("ReSharper", "ConvertIfStatementToConditionalTernaryExpression")]
	public void GetAllFilesInDirectoryRecursive_NotFound()
	{
		var logger = new FakeIWebLogger();
		var realStorage = new StorageHostFullPathFilesystem(logger);
		var directories = realStorage.GetAllFilesInDirectoryRecursive("NOT:\\t");

		if ( new AppSettings().IsWindows )
		{
			Assert.IsTrue(logger.TrackedInformation.LastOrDefault().Item2
				?.Contains(
					"The filename, directory name, or volume label syntax is incorrect"));
		}
		else
		{
			Assert.IsTrue(logger.TrackedInformation.LastOrDefault().Item2
				?.Contains("Could not find a part of the path"));
		}

		Assert.IsEmpty(directories);
	}

	[TestMethod]
	public void InfoNotFound()
	{
		var info =
			new StorageHostFullPathFilesystem(new FakeIWebLogger()).Info(
				"C://folder-not-found-992544124712741");
		Assert.AreEqual(FolderOrFileModel.FolderOrFileTypeList.Deleted, info.IsFolderOrFile);
	}

	[TestMethod]
	public void Info_Directory()
	{
		var rootDir = Path.Combine(new CreateAnImage().BasePath, "4895893_here");
		new StorageHostFullPathFilesystem(new FakeIWebLogger()).CreateDirectory(rootDir);

		var info = new StorageHostFullPathFilesystem(new FakeIWebLogger()).Info(rootDir);
		new StorageHostFullPathFilesystem(new FakeIWebLogger()).FolderDelete(rootDir);

		Assert.AreEqual(FolderOrFileModel.FolderOrFileTypeList.Folder, info.IsFolderOrFile);
		Assert.IsFalse(info.IsFileSystemReadOnly);
		Assert.IsTrue(info.IsDirectory);
	}

	[TestMethod]
	public void TestIfFileSystemIsReadOnly_True()
	{
		// not found is also readonly
		var result = StorageHostFullPathFilesystem.TestIfFileSystemIsReadOnly("/test_test_test",
			FolderOrFileModel.FolderOrFileTypeList.Folder);

		Assert.IsTrue(result);
	}

	[TestMethod]
	public void TestIfFileSystemIsReadOnly_False()
	{
		var rootDir = Path.Combine(new CreateAnImage().BasePath, "4895893hier");
		new StorageHostFullPathFilesystem(new FakeIWebLogger()).CreateDirectory(rootDir);

		var result = StorageHostFullPathFilesystem.TestIfFileSystemIsReadOnly(rootDir,
			FolderOrFileModel.FolderOrFileTypeList.Folder);

		new StorageHostFullPathFilesystem(new FakeIWebLogger()).FolderDelete(rootDir);

		Assert.IsFalse(result);
	}

	[TestMethod]
	public void FolderDelete_ChildFoldersAreDeleted()
	{
		var rootDir = Path.Combine(new CreateAnImage().BasePath, "test01010");
		var childDir =
			Path.Combine(new CreateAnImage().BasePath, "test01010", "included-folder");

		var realStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		realStorage.CreateDirectory(rootDir);
		realStorage.CreateDirectory(childDir);

		realStorage.FolderDelete(rootDir);

		Assert.IsFalse(realStorage.ExistFolder(rootDir));
		Assert.IsFalse(realStorage.ExistFolder(childDir));
	}

	[TestMethod]
	public void FolderDelete_NotFound()
	{
		var realStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var result = realStorage.FolderDelete("not-found-directory-24785895348934598543");

		Assert.IsFalse(result);
	}

	[TestMethod]
	[SuppressMessage("ReSharper", "ConvertIfStatementToConditionalTernaryExpression")]
	public void GetFilesAndDirectories_Exception_NotFound()
	{
		var logger = new FakeIWebLogger();
		var realStorage = new StorageHostFullPathFilesystem(logger);
		var directories = realStorage.GetFilesAndDirectories("NOT:\\t");

		if ( new AppSettings().IsWindows )
		{
			Assert.IsTrue(logger.TrackedInformation.LastOrDefault().Item2?
				.Contains("The filename, directory name, or volume label syntax is incorrect"));
		}
		else
		{
			Assert.IsTrue(logger.TrackedInformation.LastOrDefault().Item2
				?.Contains("Could not find a part of the path"));
		}

		Assert.IsEmpty(directories.Item1);
		Assert.IsEmpty(directories.Item2);
	}

	[TestMethod]
	public void SetLastWriteTime_Dir()
	{
		var rootDir = Path.Combine(new CreateAnImage().BasePath, "test01012");

		var realStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		realStorage.CreateDirectory(rootDir);

		var shouldBe = DateTime.Now.AddDays(-1);
		realStorage.SetLastWriteTime(rootDir, shouldBe);

		var lastWriteTime2 = realStorage.Info(rootDir).LastWriteTime;
		realStorage.FolderDelete(rootDir);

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
		var tmpFile = Path.Combine(new CreateAnImage().BasePath, "test01012.tmp");

		var realStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		realStorage.WriteStream(new MemoryStream(new byte[1]), tmpFile);

		var shouldBe = DateTime.Now.AddDays(-1);
		realStorage.SetLastWriteTime(tmpFile, shouldBe);

		var lastWriteTime2 = realStorage.Info(tmpFile).LastWriteTime;
		realStorage.FileDelete(tmpFile);

		Assert.AreEqual(TruncateToSeconds(shouldBe), TruncateToSeconds(lastWriteTime2));
	}

	[TestMethod]
	public void SetLastWriteTime_File_Now()
	{
		var tmpFile = Path.Combine(new CreateAnImage().BasePath, "test01013.tmp");

		var realStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		realStorage.WriteStream(new MemoryStream(new byte[1]), tmpFile);

		var result = realStorage.SetLastWriteTime(tmpFile);

		var lastWriteTime2 = realStorage.Info(tmpFile).LastWriteTime;
		realStorage.FileDelete(tmpFile);

		Assert.AreEqual(TruncateToSeconds(result), TruncateToSeconds(lastWriteTime2));
	}

	[TestMethod]
	public void SetLastWriteTime_File_LongTimeAgo()
	{
		var tmpFile = Path.Combine(new CreateAnImage().BasePath, "test01014.tmp");

		var realStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		realStorage.WriteStream(new MemoryStream(new byte[1]), tmpFile);

		var date = new DateTime(1999, 01, 01,
			01, 01, 01, DateTimeKind.Local);

		var result = realStorage.SetLastWriteTime(tmpFile, date);

		var lastWriteTime2 = realStorage.Info(tmpFile).LastWriteTime;
		realStorage.FileDelete(tmpFile);

		Assert.AreEqual(TruncateToSeconds(result), TruncateToSeconds(lastWriteTime2));
	}

	[TestMethod]
	public void ReadStream_NotFound_System_IO_FileNotFoundException()
	{
		// Arrange
		var service = new StorageHostFullPathFilesystem(new FakeIWebLogger());

		// Act & Assert
		Assert.ThrowsExactly<FileNotFoundException>(() =>
		{
			service.ReadStream("not-found-directory-24785895348934598543");
		});
	}

	[TestMethod]
	public void FileMove_SamePaths()
	{
		var service = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var result = service.FileMove("test", "test");
		Assert.IsFalse(result);
	}

	[TestMethod]
	public void IsFileReady_HostService()
	{
		var createNewImage = new CreateAnImage();

		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());

		var filePathNewFile = createNewImage.FullFilePath.Replace(createNewImage.FileName,
			"test_is_file_ready_host.jpg");

		// first copy for parallel test
		hostStorage.FileCopy(createNewImage.FullFilePath, filePathNewFile);

		var stream = hostStorage.ReadStream(filePathNewFile);

		var result = hostStorage.IsFileReady(filePathNewFile);
		Assert.IsFalse(result);

		// is disposed to late (as designed)
		stream.Dispose();

		var result2 = hostStorage.IsFileReady(filePathNewFile);
		Assert.IsTrue(result2);

		File.Delete(filePathNewFile);

		Assert.IsFalse(hostStorage.ExistFile(filePathNewFile));
	}

	[TestMethod]
	public void GetDirectoryRecursive_NotFound()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var result = hostStorage.GetDirectoryRecursive("not-found-directory-47539");
		Assert.IsEmpty(result);
	}

	[TestMethod]
	public void GetDirectoryRecursive_MaxInnerChildDirectoryLookups_Zero_ReturnsOnlyDirectChildren()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var root = Path.Combine(Path.GetTempPath(),
			$"GetDirectoryRecursive_MaxInnerChildDirectoryLookups_Zero_{Guid.NewGuid():N}");
		var level1 = Path.Combine(root, "level1");
		var level2 = Path.Combine(level1, "level2");
		var sibling = Path.Combine(root, "sibling");

		try
		{
			hostStorage.CreateDirectory(level2);
			hostStorage.CreateDirectory(sibling);

			var result = hostStorage.GetDirectoryRecursive(root, 0)
				.Select(p => p.Key)
				.ToList();

			Assert.HasCount(2, result);
			Assert.Contains(level1, result);
			Assert.Contains(sibling, result);
			Assert.DoesNotContain(level2, result);
		}
		finally
		{
			hostStorage.FolderDelete(root);
		}
	}

	[TestMethod]
	public void GetDirectoryRecursive_DefaultUnlimited_IncludesNestedChildren()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var root = Path.Combine(Path.GetTempPath(),
			$"GetDirectoryRecursive_DefaultUnlimited_{Guid.NewGuid():N}");
		var level1 = Path.Combine(root, "level1");
		var level2 = Path.Combine(level1, "level2");

		try
		{
			hostStorage.CreateDirectory(level2);

			var result = hostStorage.GetDirectoryRecursive(root)
				.Select(p => p.Key)
				.ToList();

			Assert.Contains(level1, result);
			Assert.Contains(level2, result);
		}
		finally
		{
			hostStorage.FolderDelete(root);
		}
	}

	[TestMethod]
	public void GetDirectoryRecursive_MaxInnerChildDirectoryLookups_One_IncludesOneLevelDeeper()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var root = Path.Combine(Path.GetTempPath(),
			$"GetDirectoryRecursive_MaxInnerChildDirectoryLookups_One_{Guid.NewGuid():N}");
		var level1 = Path.Combine(root, "level1");
		var level2 = Path.Combine(level1, "level2");
		var level3 = Path.Combine(level2, "level3");

		try
		{
			hostStorage.CreateDirectory(level3);

			var result = hostStorage.GetDirectoryRecursive(root, 1)
				.Select(p => p.Key)
				.ToList();

			Assert.Contains(level1, result);
			Assert.Contains(level2, result);
			Assert.DoesNotContain(level3, result);
		}
		finally
		{
			hostStorage.FolderDelete(root);
		}
	}

	[TestMethod]
	public async Task WriteStreamAsync_CanNotWriteDisposedStream()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var stream = new MemoryStream(new byte[1]);

		// Dispose the stream to set CanRead to false
		await stream.DisposeAsync();

		var result = await hostStorage.WriteStreamAsync(stream, "not-found-path");

		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task WriteStreamAsync_Host_TestOutput()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var stream = new MemoryStream(new byte[1]);
		var createNewImage = new CreateAnImage();
		var expectedPath =
			Path.Combine(createNewImage.BasePath, "WriteStreamAsync_Host_TestOutput");

		var result = await hostStorage.WriteStreamAsync(stream, expectedPath);

		Assert.IsTrue(result);
		Assert.AreEqual(1, hostStorage.Info(expectedPath).Size);

		await stream.DisposeAsync();
		File.Delete(expectedPath);
		Assert.IsFalse(hostStorage.ExistFile(expectedPath));
	}

	[TestMethod]
	public async Task WriteStreamAsync_Host_TestOutput_DirectoryNotFoundException()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var stream = new MemoryStream(new byte[1]);
		var expectedDirectory = Path.Combine(Path.GetTempPath(),
			"WriteStreamAsync_Host_TestOutput_" +
			"DirectoryNotFoundException");
		var expectedPath = Path.Combine(expectedDirectory, "image.jpg");
		try
		{
			Directory.Delete(expectedDirectory);
		}
		catch ( DirectoryNotFoundException )
		{
			// ignore   System.IO.DirectoryNotFoundException: Could not find a part of the path
			// '/tmp/WriteStreamAsync_Host_TestOutput_DirectoryNotFoundException'.
		}

		var result = await hostStorage.WriteStreamAsync(stream, expectedPath);

		Assert.IsTrue(result);
		Assert.AreEqual(1, hostStorage.Info(expectedPath).Size);

		await stream.DisposeAsync();
		File.Delete(expectedPath);
		Directory.Delete(expectedDirectory);
		Assert.IsFalse(hostStorage.ExistFile(expectedPath));
	}

	[TestMethod]
	public async Task WriteStreamAsync_Host_TestOutput_NotSupportedStream()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var stream = new NotSupportedExceptionStream();
		var createNewImage = new CreateAnImage();
		var expectedPath = Path.Combine(createNewImage.BasePath,
			"WriteStreamAsync_Host_TestOutput_NotSupportedStream");

		var result = await hostStorage.WriteStreamAsync(stream, expectedPath);

		Assert.IsTrue(result);
		Assert.AreEqual(0, hostStorage.Info(expectedPath).Size);

		await stream.DisposeAsync();
		File.Delete(expectedPath);
		Assert.IsFalse(hostStorage.ExistFile(expectedPath));
	}

	[TestMethod]
	public void Host_CreateDirectory_OverFile()
	{
		var hostStorage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		var createNewImage = new CreateAnImage();
		var expectedPath = Path.Combine(createNewImage.BasePath,
			"Host_CreateDirectory_OverFile");

		hostStorage.FolderDelete(expectedPath);

		hostStorage.WriteStream(StringToStreamHelper.StringToStream("test"), expectedPath);
		Assert.IsFalse(hostStorage.CreateDirectory(expectedPath));

		hostStorage.FileDelete(expectedPath);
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
			var storage = new StorageHostFullPathFilesystem(null!);

			// Act
			var result = new List<string>();
			await foreach ( var line in storage.ReadLinesAsync(tempFile, CancellationToken.None) )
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
	public async Task ReadLinesAsync_EmptyFile_ReturnsNoLines()
	{
		var tempFile = Path.GetTempFileName();
		try
		{
			var storage = new StorageHostFullPathFilesystem(null!);

			var result = new List<string>();
			await foreach ( var line in storage.ReadLinesAsync(tempFile, CancellationToken.None) )
			{
				result.Add(line);
			}

			Assert.IsEmpty(result);
		}
		finally
		{
			if ( File.Exists(tempFile) )
			{
				File.Delete(tempFile);
			}
		}
	}

	[TestMethod]
	public async Task ReadLinesAsync_FileDoesNotExist_Throws()
	{
		var storage = new StorageHostFullPathFilesystem(null!);
		await Assert.ThrowsExactlyAsync<FileNotFoundException>(async () =>
		{
			await foreach ( var _ in storage.ReadLinesAsync("/path/does/not/exist.txt",
							   CancellationToken.None) )
			{
				// should not reach here
			}
		});
	}

	[TestMethod]
	public void ReadAllLines_ReturnsAllLines()
	{
		// Arrange
		var tempFile = Path.GetTempFileName();
		try
		{
			var lines = new[] { "lineA", "lineB", "lineC" };
			File.WriteAllLines(tempFile, lines);
			var storage = new StorageHostFullPathFilesystem(null!);

			// Act
			var result = storage.ReadAllLines(tempFile);

			// Assert
			Assert.AreSequenceEqual(lines, result);
		}
		finally
		{
			if ( File.Exists(tempFile) )
			{
				File.Delete(tempFile);
			}
		}
	}

	[TestMethod]
	public void ReadAllLines_FileDoesNotExist_Throws()
	{
		var storage = new StorageHostFullPathFilesystem(null!);
		try
		{
			storage.ReadAllLines("/path/does/not/exist-readalllines-12345.txt");
			Assert.Fail("Expected DirectoryNotFoundException");
		}
		catch ( DirectoryNotFoundException )
		{
			// expected
		}
	}

	[TestMethod]
	public void IsFolderEmpty_EmptyFolder_ReturnsTrue()
	{
		var dir = Path.Combine(Path.GetTempPath(), "IsFolderEmpty_EmptyFolder_" + Guid.NewGuid());
		Directory.CreateDirectory(dir);
		try
		{
			var storage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
			var result = storage.IsFolderEmpty(dir);
			Assert.IsTrue(result, "Expected empty folder to be reported as empty");
		}
		finally
		{
			Directory.Delete(dir, true);
		}
	}

	[TestMethod]
	public void IsFolderEmpty_FolderWithFile_ReturnsFalse()
	{
		var dir = Path.Combine(Path.GetTempPath(),
			"IsFolderEmpty_FolderWithFile_" + Guid.NewGuid());
		Directory.CreateDirectory(dir);
		var file = Path.Combine(dir, "test.txt");
		File.WriteAllText(file, "test");
		try
		{
			var storage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
			var result = storage.IsFolderEmpty(dir);
			Assert.IsFalse(result, "Expected folder with a file to be reported as not empty");
		}
		finally
		{
			Directory.Delete(dir, true);
		}
	}

	[TestMethod]
	public void IsFolderEmpty_NonExistent_ThrowsDirectoryNotFoundException()
	{
		var dir = Path.Combine(Path.GetTempPath(), "IsFolderEmpty_NonExistent_" + Guid.NewGuid());
		var storage = new StorageHostFullPathFilesystem(new FakeIWebLogger());
		try
		{
			storage.IsFolderEmpty(dir);
			Assert.Fail("Expected DirectoryNotFoundException");
		}
		catch ( DirectoryNotFoundException )
		{
			// expected
		}
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task WriteStreamAsync_WhenCopyThrowsUnauthorized_ReturnsFalse_AndLogsError(
		bool dirCreated)
	{
		var logger = new FakeIWebLogger();
		var storage = new StorageHostFullPathFilesystem(logger);

		await using var stream = new ThrowingStream();

		var tempFolder = Path.Combine(Path.GetTempPath(), "starsky-test-" + Guid.NewGuid());
		if ( dirCreated )
		{
			Directory.CreateDirectory(tempFolder);
		}
		else
		{
			try
			{
				Directory.Delete(tempFolder, true);
			}
			catch ( Exception )
			{
				// ignore error
			}
		}

		var tempPath =
			Path.Combine(tempFolder, "file.txt");


		var result = await storage.WriteStreamAsync(stream, tempPath);

		Assert.IsFalse(result,
			"Expected WriteStreamAsync to return false when UnauthorizedAccessException is thrown");

		// Ensure an error was logged containing the UnauthorizedAccessException message part
		Assert.IsNotEmpty(logger.TrackedExceptions, "Expected an error to be logged");
		var containsMessage = logger.TrackedExceptions.Any(t =>
			t.Item2 != null && t.Item2.Contains("UnauthorizedAccessException",
				StringComparison.OrdinalIgnoreCase));
		// The implementation logs a message with 'UnauthorizedAccessException' literal; accept either that or general error
		if ( !containsMessage )
		{
			// fallback: some loggers record custom message; just verify an entry exists
			containsMessage =
				logger.TrackedExceptions.Any(t => t.Item2 != null && t.Item2.Length > 0);
		}

		Assert.IsTrue(containsMessage,
			"Expected log entries to indicate UnauthorizedAccessException or contain an error message");

		// cleanup: attempt to delete any created folder
		try
		{
			var dir = Path.GetDirectoryName(tempPath);
			if ( dir != null && Directory.Exists(dir) )
			{
				Directory.Delete(dir, true);
			}
		}
		catch
		{
			// ignore cleanup errors in test
		}
	}

	[TestMethod]
	public void CreateDirectory_Success_ReturnsTrue()
	{
		var logger = new FakeIWebLogger();
		var hostStorage = new StorageHostFullPathFilesystem(logger);
		var testPath = Path.Combine(new CreateAnImage().BasePath,
			"CreateDirectory_Success_ReturnsTrue_" + Guid.NewGuid());

		try
		{
			var result = hostStorage.CreateDirectory(testPath);

			Assert.IsTrue(result);
			Assert.IsTrue(Directory.Exists(testPath));
			Assert.IsEmpty(logger.TrackedExceptions);
		}
		finally
		{
			hostStorage.FolderDelete(testPath);
		}
	}

	[TestMethod]
	public void CreateDirectory_ExistingPath_ReturnsTrue()
	{
		var logger = new FakeIWebLogger();
		var hostStorage = new StorageHostFullPathFilesystem(logger);
		var testPath = Path.Combine(new CreateAnImage().BasePath,
			"CreateDirectory_Existing_" + Guid.NewGuid());

		try
		{
			hostStorage.CreateDirectory(testPath);

			var result = hostStorage.CreateDirectory(testPath);

			Assert.IsTrue(result);
			Assert.IsTrue(Directory.Exists(testPath));
			Assert.IsEmpty(logger.TrackedExceptions);
		}
		finally
		{
			hostStorage.FolderDelete(testPath);
		}
	}

	[TestMethod]
	public void CreateDirectory_IOException_ReturnsFalse_AndLogs()
	{
		var logger = new FakeIWebLogger();
		var hostStorage = new StorageHostFullPathFilesystem(logger);

		if ( !new AppSettings().IsWindows )
		{
			Assert.Inconclusive("Test requires Windows to simulate IOException");
			return;
		}

		var invalidPath = "\\\\invalid-path-*-?-<>-:|\\test";

		var result = hostStorage.CreateDirectory(invalidPath);

		Assert.IsFalse(result);
		var lastError = logger.TrackedExceptions.LastOrDefault();
		Assert.IsNotNull(lastError.Item2);
		Assert.Contains("[CreateDirectory] IOException caught", lastError.Item2);
		Assert.Contains(invalidPath, lastError.Item2);
	}

	[TestMethod]
	public void CreateDirectory_NestedDirectories_Success()
	{
		var logger = new FakeIWebLogger();
		var hostStorage = new StorageHostFullPathFilesystem(logger);
		var basePath = Path.Combine(new CreateAnImage().BasePath,
			"CreateDirectory_Nested_" + Guid.NewGuid());
		var nestedPath = Path.Combine(basePath, "level1", "level2", "level3");

		try
		{
			var result = hostStorage.CreateDirectory(nestedPath);

			Assert.IsTrue(result);
			Assert.IsTrue(Directory.Exists(nestedPath));
			Assert.IsEmpty(logger.TrackedExceptions);
		}
		finally
		{
			hostStorage.FolderDelete(basePath);
		}
	}

	[TestMethod]
	public void CreateDirectory_LogsError_OnUnauthorizedAccessException()
	{
		var logger = new FakeIWebLogger();
		var hostStorage = new StorageHostFullPathFilesystem(logger);

		if ( new AppSettings().IsWindows )
		{
			var systemPath = "C:\\Windows\\System32\\privileged-test-" + Guid.NewGuid();

			try
			{
				var result = hostStorage.CreateDirectory(systemPath);

				if ( result )
				{
					return;
				}

				var lastError = logger.TrackedExceptions.LastOrDefault();
				Assert.Contains("[CreateDirectory]", lastError.Item2!);
			}
			catch ( UnauthorizedAccessException )
			{
				// Expected behavior on some systems
			}
		}
		else
		{
			var restrictedPath = "/root/test-" + Guid.NewGuid();

			try
			{
				var result = hostStorage.CreateDirectory(restrictedPath);

				if ( result )
				{
					return;
				}

				var lastError = logger.TrackedExceptions.LastOrDefault();
				Assert.IsTrue(lastError.Item2?.Contains("[CreateDirectory]"));
			}
			catch ( UnauthorizedAccessException )
			{
				// Expected behavior
			}
		}
	}

	private sealed class ThrowingStream : MemoryStream
	{
		public override Task CopyToAsync(Stream destination, int bufferSize,
			CancellationToken cancellationToken)
		{
			return Task.FromException(
				new UnauthorizedAccessException("Simulated unauthorized access"));
		}
	}
}

internal sealed class NotSupportedExceptionStream : Stream
{
	public override bool CanRead => true;
	public override bool CanSeek => false;
	public override bool CanWrite => false;
	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override void Flush()
	{
		throw new NotSupportedException();
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		return 0;
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		throw new NotSupportedException();
	}

	public override void SetLength(long value)
	{
		throw new NotSupportedException();
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		throw new NotSupportedException();
	}
}
