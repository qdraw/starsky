using System;
using System.Threading;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.http.Streaming;
using starsky.foundation.platform.Models;

namespace starskytest.starsky.foundation.http.Streaming;

[TestClass]
public sealed class ZipExpandHelperTest
{
	public TestContext TestContext { get; set; } = null!;

	private static (AppSettings, string) CreateTemp()
	{
		var folder = Path.Combine(Path.GetTempPath(), "zip_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return (new AppSettings { TempFolder = folder }, folder);
	}

	private static string CreateZip(string folder, Action<ZipArchive> fill)
	{
		var dir = Path.Combine(folder, "stream_zipsrc");
		Directory.CreateDirectory(dir);
		var path = Path.Combine(dir, "photos.zip");
		using var fs = new FileStream(path, FileMode.Create);
		using ( var archive = new ZipArchive(fs, ZipArchiveMode.Create) )
		{
			fill(archive);
		}

		return path;
	}

	private static void AddEntry(ZipArchive archive, string name, byte[] data,
		CompressionLevel level = CompressionLevel.Fastest)
	{
		var entry = archive.CreateEntry(name, level);
		using var stream = entry.Open();
		stream.Write(data);
	}

	[TestMethod]
	public async Task ExpandAsync_NonZip_Unchanged()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ZipExpandHelper.ExpandAsync([Path.Combine(folder, "a.jpg")],
				settings, TestContext.CancellationToken);
			Assert.HasCount(1, result);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_Zip_ExtractsSupportedFlattenedAndDeletesZip()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a =>
			{
				AddEntry(a, "../../escape.jpg", [1, 2]); // zip-slip attempt
				AddEntry(a, "sub/dir/b.jpg", [3]);
				AddEntry(a, "other/b.jpg", [4]); // duplicate name
				AddEntry(a, "readme.txt", [5]); // not supported
				AddEntry(a, "__MACOSX/c.jpg", [6]);
				AddEntry(a, "nested.zip", [7]);
			});

			var result = await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken);

			Assert.HasCount(3, result);
			foreach ( var path in result )
			{
				Assert.IsTrue(File.Exists(path));
				Assert.StartsWith(folder, path);
				Assert.AreEqual(folder, Directory.GetParent(Path.GetDirectoryName(path)!)!.FullName);
			}

			Assert.IsFalse(File.Exists(zip));
			Assert.IsFalse(File.Exists(Path.Combine(Path.GetTempPath(), "escape.jpg")));
			Assert.HasCount(3, new HashSet<string?>(result.ConvertAll(Path.GetFileName)));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_HighCompressionRatio_Rejected()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			// 20 MB of zeros compresses to ~20 KB: ratio far above the limit
			var zip = CreateZip(folder,
				a => AddEntry(a, "bomb.jpg", new byte[20 * 1024 * 1024],
					CompressionLevel.SmallestSize));

			await Assert.ThrowsAsync<InvalidDataException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken));

			Assert.AreEqual(0, CountFiles(folder, "bomb*"));
			Assert.IsFalse(File.Exists(zip));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_InvalidZip_Rejected()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var dir = Path.Combine(folder, "stream_bad");
			Directory.CreateDirectory(dir);
			var zip = Path.Combine(dir, "bad.zip");
			await File.WriteAllBytesAsync(zip, [1, 2, 3, 4], TestContext.CancellationToken);

			await Assert.ThrowsAsync<InvalidDataException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	private static int CountFiles(string folder, string pattern)
	{
		return Directory.GetFiles(folder, pattern, SearchOption.AllDirectories).Length;
	}

	[TestMethod]
	public async Task ExpandAsync_FolderAndHiddenEntries_Skipped()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a =>
			{
				a.CreateEntry("photos/"); // folder entry
				AddEntry(a, ".hidden.jpg", [1]);
				AddEntry(a, "keep.jpg", [2]);
			});

			var result = await ZipExpandHelper.ExpandAsync([zip], settings,
				TestContext.CancellationToken);

			Assert.HasCount(1, result);
			Assert.EndsWith("keep.jpg", result[0]);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_TooManyEntries_Rejected()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a =>
			{
				for ( var i = 0; i <= ZipExpandHelper.MaxEntries; i++ )
				{
					a.CreateEntry($"{i}.jpg", CompressionLevel.NoCompression);
				}
			});

			await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_MissingZip_ThrowsIoException()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var other = Path.Combine(folder, "other.jpg");
			await Assert.ThrowsAsync<FileNotFoundException>(async () =>
				await ZipExpandHelper.ExpandAsync([other, Path.Combine(folder, "missing.zip")],
					settings, TestContext.CancellationToken));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_Cancelled_ThrowsOperationCanceled()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a => AddEntry(a, "a.jpg", [1]));
			using var cts = new CancellationTokenSource();
			await cts.CancelAsync();

			await Assert.ThrowsAsync<OperationCanceledException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, cts.Token));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_ZipOutsideStreamFolder_ParentKept()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a => AddEntry(a, "a.jpg", [1]));
			var plainFolder = Path.Combine(folder, "plain");
			Directory.CreateDirectory(plainFolder);
			var plainZip = Path.Combine(plainFolder, "photos.zip");
			File.Move(zip, plainZip);

			await ZipExpandHelper.ExpandAsync([plainZip], settings, TestContext.CancellationToken);

			Assert.IsFalse(File.Exists(plainZip));
			Assert.IsTrue(Directory.Exists(plainFolder));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_RejectedAfterExtractingEntry_RemovesExtractedFiles()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a =>
			{
				AddEntry(a, "a.jpg", [1, 2]);
				AddEntry(a, "bomb.jpg", new byte[20 * 1024 * 1024], CompressionLevel.SmallestSize);
			});

			await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken));

			Assert.IsEmpty(Directory.GetDirectories(folder, "stream_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task CopyWithLimitAsync_OverLimit_Throws()
	{
		using var input = new MemoryStream(new byte[100]);
		using var output = new MemoryStream();

		await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
			await ZipExpandHelper.CopyWithLimitAsync(input, output, 99,
				TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task CopyWithLimitAsync_AtLimit_ReturnsWritten()
	{
		using var input = new MemoryStream(new byte[100]);
		using var output = new MemoryStream();

		var written = await ZipExpandHelper.CopyWithLimitAsync(input, output, 100,
			TestContext.CancellationToken);

		Assert.AreEqual(100, written);
	}

	[TestMethod]
	[DataRow(1, 100, 0)] // entry larger than the entry limit
	[DataRow(100, 5, 4)] // total with already written bytes larger than the total limit
	public void ValidateEntrySize_TooLarge_Throws(long maxEntry, long maxTotal, long alreadyWritten)
	{
		using var stream = new MemoryStream();
		using ( var archive = new ZipArchive(stream, ZipArchiveMode.Create, true) )
		{
			AddEntry(archive, "a.jpg", [1, 2, 3]);
		}

		stream.Position = 0;
		using var read = new ZipArchive(stream, ZipArchiveMode.Read);

		Assert.ThrowsExactly<InvalidDataException>(() =>
			ZipExpandHelper.ValidateEntrySize(read.Entries[0], alreadyWritten, maxEntry,
				maxTotal));
	}

	[TestMethod]
	public async Task ExpandAsync_TempFolderIsAFile_IoExceptionIsNotWrapped()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a => AddEntry(a, "a.jpg", [1]));
			var fileAsFolder = Path.Combine(folder, "file_as_folder");
			await File.WriteAllBytesAsync(fileAsFolder, [1], TestContext.CancellationToken);
			settings.TempFolder = fileAsFolder;

			await Assert.ThrowsAsync<IOException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task ExpandAsync_UnexpectedException_WrappedAsInvalidData()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var zip = CreateZip(folder, a => AddEntry(a, "a.jpg", [1]));
			settings.TempFolder = "bad\0folder"; // null character in the path

			await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
				await ZipExpandHelper.ExpandAsync([zip], settings, TestContext.CancellationToken));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
	[UnsupportedOSPlatform("windows")]
	public async Task ExpandAsync_CleanupNotPossible_StillThrowsOriginal()
	{
		var (settings, folder) = CreateTemp();
		var locked = Path.Combine(folder, "stream_locked");
		try
		{
			var zip = CreateZip(folder, a => AddEntry(a, "a.jpg", [1]));
			Directory.CreateDirectory(locked);
			var lockedFile = Path.Combine(locked, "x.jpg");
			await File.WriteAllBytesAsync(lockedFile, [1], TestContext.CancellationToken);
			File.SetUnixFileMode(locked, UnixFileMode.None);

			// the second path does not exist: cleanup meets the locked folder, the error stays
			await Assert.ThrowsAsync<FileNotFoundException>(async () =>
				await ZipExpandHelper.ExpandAsync([lockedFile, zip,
					Path.Combine(folder, "missing.zip")], settings, TestContext.CancellationToken));
		}
		finally
		{
			File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite |
										 UnixFileMode.UserExecute);
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public void DeleteWithParent_RootPath_NoParentNoException()
	{
		var root = Path.GetPathRoot(Path.GetTempPath())!;
		ZipExpandHelper.DeleteWithParent(root);

		Assert.IsTrue(Directory.Exists(root));
	}
}
