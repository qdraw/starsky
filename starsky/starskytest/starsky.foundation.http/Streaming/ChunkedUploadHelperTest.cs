using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.http.Streaming;
using starsky.foundation.platform.Models;

namespace starskytest.starsky.foundation.http.Streaming;

[TestClass]
public sealed class ChunkedUploadHelperTest
{
	public TestContext TestContext { get; set; } = null!;

	private static (AppSettings, string) CreateTemp()
	{
		var folder = Path.Combine(Path.GetTempPath(), "chunk_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return (new AppSettings { TempFolder = folder }, folder);
	}

	private static MemoryStream Bytes(params byte[] data)
	{
		return new MemoryStream(data);
	}

	[TestMethod]
	public async Task AddChunkAsync_AllChunksOutOfOrder_MergesInOrder()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			byte[] all = [1, 2, 3, 4, 5, 6];
			var sha = Convert.ToHexString(SHA256.HashData(all));

			var r1 = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(5, 6),
				new ChunkInfo { UploadId = "upload_1234", Index = 2, Total = 3, FileName = "my photo.jpg", ExpectedFileSize = 6, ExpectedSha256 = sha }, TestContext.CancellationToken);
			var r2 = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 3, FileName = "my photo.jpg", ExpectedFileSize = 6, ExpectedSha256 = sha }, TestContext.CancellationToken);
			var r3 = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(3, 4),
				new ChunkInfo { UploadId = "upload_1234", Index = 1, Total = 3, FileName = "my photo.jpg", ExpectedFileSize = 6, ExpectedSha256 = sha }, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.Incomplete, r1.Status);
			Assert.AreEqual(ChunkedUploadStatus.Incomplete, r2.Status);
			Assert.AreEqual(2, r2.Received);
			Assert.AreEqual(ChunkedUploadStatus.Complete, r3.Status);
			Assert.AreSequenceEqual(all, await File.ReadAllBytesAsync(r3.MergedFilePath!, TestContext.CancellationToken));
			Assert.EndsWith(".jpg", r3.MergedFilePath!);
			Assert.IsEmpty(Directory.GetDirectories(folder, "chunks_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_WrongChecksum_Corrupt()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 1, FileName = "a.jpg", ExpectedFileSize = 2, ExpectedSha256 = new string('0', 64) }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.Corrupt, result.Status);
			Assert.IsEmpty(Directory.GetDirectories(folder, "stream_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_WrongSize_Corrupt()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var sha = Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2 }));
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 1, FileName = "a.jpg", ExpectedFileSize = 99, ExpectedSha256 = sha }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.Corrupt, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("  ")]
	public async Task AddChunkAsync_LastChunkWithoutChecksum_BadRequestAndChunkKept(string? sha)
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 1, FileName = "a.jpg", ExpectedSha256 = sha }, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
			Assert.IsNull(result.MergedFilePath);
			Assert.HasCount(1, Directory.GetFiles(Directory.GetDirectories(folder, "chunks_*").Single(), "*.part"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_NotLastChunkWithoutChecksum_Incomplete()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 2, FileName = "a.jpg" }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.Incomplete, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	[DataRow("zz")]
	[DataRow("abc123")]
	public async Task AddChunkAsync_MalformedChecksum_BadRequest(string sha)
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 2, FileName = "a.jpg", ExpectedSha256 = sha }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	[DataRow("../evil")]
	[DataRow("a/b/c/d/e/f/g/h")]
	[DataRow("short")]
	[DataRow("")]
	[DataRow("upload_1234\n")]
	public async Task AddChunkAsync_InvalidUploadId_BadRequest(string id)
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = id, Index = 0, Total = 1, FileName = "a.jpg" }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	[DataRow(-1, 2)]
	[DataRow(2, 2)]
	[DataRow(0, 0)]
	[DataRow(0, ChunkedUploadHelper.MaxChunks + 1)]
	public async Task AddChunkAsync_InvalidIndex_BadRequest(int index, int total)
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_1234", Index = index, Total = total, FileName = "a.jpg" }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_OtherOwnerSameUploadId_DoesNotShareChunks()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 2, FileName = "a.jpg", Owner = "alice", Destination = "/" }, TestContext.CancellationToken);
			var other = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(3, 4),
				new ChunkInfo { UploadId = "upload_1234", Index = 1, Total = 2, FileName = "a.jpg", ExpectedSha256 = new string('a', 64), Owner = "bob", Destination = "/" }, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.Incomplete, other.Status);
			Assert.HasCount(2, Directory.GetDirectories(folder, "chunks_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_OtherDestinationSameUploadId_DoesNotShareChunks()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 2, FileName = "a.jpg", Owner = "alice", Destination = "/a" }, TestContext.CancellationToken);
			var other = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(3, 4),
				new ChunkInfo { UploadId = "upload_1234", Index = 1, Total = 2, FileName = "a.jpg", ExpectedSha256 = new string('a', 64), Owner = "alice", Destination = "/b" }, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.Incomplete, other.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_TooManyActiveUploads_TooManyUploads()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			for ( var i = 0; i < ChunkedUploadHelper.MaxActiveUploadsPerOwner; i++ )
			{
				await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = $"upload_{i:D4}", Index = 0, Total = 2, FileName = "a.jpg", Owner = "alice", Destination = "/" }, TestContext.CancellationToken);
			}

			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_new1", Index = 0, Total = 2, FileName = "a.jpg", Owner = "alice", Destination = "/" }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.TooManyUploads, result.Status);

			// an existing upload can continue, and other users are not affected
			var existing = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_0000", Index = 1, Total = 3, FileName = "a.jpg", Owner = "alice", Destination = "/" }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.Incomplete, existing.Status);
			var bob = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_new1", Index = 0, Total = 2, FileName = "a.jpg", Owner = "bob", Destination = "/" }, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.Incomplete, bob.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_StoredChunksExceedTotal_TooLargeAndFolderRemoved()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 3, FileName = "a.jpg" }, TestContext.CancellationToken);
			var chunkFolder = Directory.GetDirectories(folder, "chunks_*").Single();

			// sparse file: no real disk space is used
			await using ( var big = new FileStream(Path.Combine(chunkFolder, "000001.part"),
							 FileMode.Create) )
			{
				big.SetLength(ChunkedUploadHelper.MaxTotalBytes);
			}

			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				new ChunkInfo { UploadId = "upload_1234", Index = 2, Total = 3, FileName = "a.jpg" }, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.TooLarge, result.Status);
			Assert.IsEmpty(Directory.GetDirectories(folder, "chunks_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task CopyLimitedAsync_OverLimit_False()
	{
		var ok = await ChunkedUploadHelper.CopyLimitedAsync(Bytes(1, 2, 3), new MemoryStream(),
			2, TestContext.CancellationToken);
		Assert.IsFalse(ok);
	}

	[TestMethod]
	public void SafeFileName_Traversal_OnlyName()
	{
		var name = ChunkedUploadHelper.SafeFileName("../../etc/Pass wd.JPG");
		Assert.IsFalse(name.Contains('/'));
		Assert.EndsWith(".JPG", name);
	}

	[TestMethod]
	[DataRow("con.jpg", "con_file.jpg")]
	[DataRow("NUL.JPG", "NUL_file.JPG")]
	[DataRow("Com1.jpg", "Com1_file.jpg")]
	[DataRow("lpt9.mp4", "lpt9_file.mp4")]
	[DataRow("../../aux.jpg", "aux_file.jpg")]
	[DataRow("console.jpg", "console.jpg")]
	[DataRow("com10.jpg", "com10.jpg")]
	public void SafeFileName_WindowsDeviceName_Renamed(string input, string expected)
	{
		Assert.AreEqual(expected, ChunkedUploadHelper.SafeFileName(input));
	}

	[TestMethod]
	[DataRow(-1L)]
	[DataRow(ChunkedUploadHelper.MaxTotalBytes + 1)]
	public async Task AddChunkAsync_InvalidFileSize_TooLarge(long size)
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo
				{
					UploadId = "upload_1234",
					Index = 0,
					Total = 1,
					FileName = "a.jpg",
					ExpectedFileSize = size
				}, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.TooLarge, result.Status);
			Assert.IsEmpty(Directory.GetDirectories(folder, "chunks_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public void SafeFileName_OnlyInvalidCharacters_UsesRandomName()
	{
		var result = ChunkedUploadHelper.SafeFileName("!!!.jpg");

		Assert.EndsWith(".jpg", result);
		Assert.IsGreaterThan(".jpg".Length, result.Length);
	}

	[TestMethod]
	public async Task AddChunkAsync_StaleChunkFolder_IsRemoved()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var stale = Path.Combine(folder, "chunks_stale");
			Directory.CreateDirectory(stale);
			Directory.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-2));

			await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo
				{
					UploadId = "upload_1234",
					Index = 0,
					Total = 2,
					FileName = "a.jpg"
				}, TestContext.CancellationToken);

			Assert.IsFalse(Directory.Exists(stale));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	[DataRow("con.jpg", "con_file.jpg")]
	[DataRow("NUL.png", "NUL_file.png")]
	[DataRow("photo.a-b", "photo.unknown")]
	[DataRow("photo.", "photo.unknown")]
	[DataRow("photo", "photo.unknown")]
	[DataRow("photo.averyveryverylongextension", "photo.unknown")]
	public void SafeFileName_Cases(string input, string expected)
	{
		Assert.AreEqual(expected, ChunkedUploadHelper.SafeFileName(input));
	}

	[TestMethod]
	public void SafeFileName_Null_RandomNameWithUnknownExtension()
	{
		Assert.EndsWith(".unknown", ChunkedUploadHelper.SafeFileName(null));
	}

	[TestMethod]
	public async Task AddChunkAsync_ChunkLockedByOtherRequest_Incomplete()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 2, FileName = "a.jpg" },
				TestContext.CancellationToken);
			var chunkFolder = Directory.GetDirectories(folder, "chunks_*").Single();

			// the same chunk is being written by a retry
			await using var locked = new FileStream(
				Path.Combine(chunkFolder, "000001.part.writing"), FileMode.Create,
				FileAccess.Write, FileShare.None);
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(2),
				new ChunkInfo { UploadId = "upload_1234", Index = 1, Total = 2, FileName = "a.jpg" },
				TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.Incomplete, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_AlreadyMerging_Incomplete()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo { UploadId = "upload_1234", Index = 0, Total = 2, FileName = "a.jpg" },
				TestContext.CancellationToken);
			var chunkFolder = Directory.GetDirectories(folder, "chunks_*").Single();

			// another request won the rename of the folder
			Directory.CreateDirectory(chunkFolder + "_merging");
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(2),
				new ChunkInfo
				{
					UploadId = "upload_1234",
					Index = 1,
					Total = 2,
					FileName = "a.jpg",
					ExpectedSha256 = new string('a', 64)
				}, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.Incomplete, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_LastChunkWithoutChecksum_BadRequestAndChunksKept()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo
				{
					UploadId = "upload_nosha",
					Index = 0,
					Total = 1,
					FileName = "a.jpg"
				}, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
			Assert.HasCount(1, Directory.GetDirectories(folder, "chunks_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task AddChunkAsync_MalformedChecksum_BadRequest()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				new ChunkInfo
				{
					UploadId = "upload_badsha",
					Index = 0,
					Total = 1,
					FileName = "a.jpg",
					ExpectedSha256 = "xyz"
				}, TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task StoreChunkAsync_BiggerThanMaxChunk_ChunkTooLarge()
	{
		var (_, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.StoreChunkAsync(folder,
				new ChunkInfo { Index = 0, Total = 1 }, Bytes(1, 2, 3),
				TestContext.CancellationToken, 2);

			Assert.AreEqual(ChunkedUploadStatus.TooLarge, result?.Status);
			Assert.AreEqual("chunk too large", result?.Message);
			Assert.IsTrue(Directory.Exists(folder));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task MergeAsync_MissingChunk_Corrupt()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var chunkFolder = Path.Combine(folder, "chunks_missing");
			Directory.CreateDirectory(chunkFolder);
			await File.WriteAllBytesAsync(Path.Combine(chunkFolder, "000000.part"), [1],
				TestContext.CancellationToken);

			var result = await ChunkedUploadHelper.MergeAsync(settings, chunkFolder, 2,
				new ChunkedUploadHelper.MergeExpectation("a.jpg", null, new string('a', 64)),
				TestContext.CancellationToken);

			Assert.AreEqual(ChunkedUploadStatus.Corrupt, result.Status);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public async Task MergeAsync_MergedLargerThanMax_TooLarge()
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var chunkFolder = Path.Combine(folder, "chunks_toolarge");
			Directory.CreateDirectory(chunkFolder);
			await File.WriteAllBytesAsync(Path.Combine(chunkFolder, "000000.part"), [1, 2, 3],
				TestContext.CancellationToken);

			var result = await ChunkedUploadHelper.MergeAsync(settings, chunkFolder, 1,
				new ChunkedUploadHelper.MergeExpectation("a.jpg", null, new string('a', 64)),
				TestContext.CancellationToken, 2);

			Assert.AreEqual(ChunkedUploadStatus.TooLarge, result.Status);
			Assert.IsEmpty(Directory.GetDirectories(folder, "stream_*"));
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[TestMethod]
	public void RemoveStaleChunkFolders_TempFolderMissing_NoException()
	{
		var missing = Path.Combine(Path.GetTempPath(), "missing_" + Guid.NewGuid().ToString("N"));
		ChunkedUploadHelper.RemoveStaleChunkFolders(new AppSettings { TempFolder = missing });

		Assert.IsFalse(Directory.Exists(missing));
	}

	[TestMethod]
	public void CleanupFolder_NotDeletable_NoException()
	{
		var (_, folder) = CreateTemp();
		var locked = Path.Combine(folder, "locked");
		Directory.CreateDirectory(locked);
		var file = Path.Combine(locked, "a.part");
		File.WriteAllBytes(file, [1]);
		try
		{
			if ( OperatingSystem.IsWindows() )
			{
				// an open file can not be deleted on Windows
				using var _ = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
				ChunkedUploadHelper.CleanupFolder(locked);
				Assert.IsTrue(File.Exists(file));
			}
			else
			{
				File.SetUnixFileMode(locked, UnixFileMode.None);
				ChunkedUploadHelper.CleanupFolder(locked);
				Assert.IsTrue(Directory.Exists(locked));
				File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite |
											 UnixFileMode.UserExecute);
			}
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}
}
