using System;
using System.IO;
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
				"upload_1234", 2, 3, "my photo.jpg", 6, sha, TestContext.CancellationToken);
			var r2 = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				"upload_1234", 0, 3, "my photo.jpg", 6, sha, TestContext.CancellationToken);
			var r3 = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(3, 4),
				"upload_1234", 1, 3, "my photo.jpg", 6, sha, TestContext.CancellationToken);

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
				"upload_1234", 0, 1, "a.jpg", 2, new string('0', 64), TestContext.CancellationToken);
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
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1, 2),
				"upload_1234", 0, 1, "a.jpg", 99, null, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.Corrupt, result.Status);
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
	public async Task AddChunkAsync_InvalidUploadId_BadRequest(string id)
	{
		var (settings, folder) = CreateTemp();
		try
		{
			var result = await ChunkedUploadHelper.AddChunkAsync(settings, Bytes(1),
				id, 0, 1, "a.jpg", null, null, TestContext.CancellationToken);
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
				"upload_1234", index, total, "a.jpg", null, null, TestContext.CancellationToken);
			Assert.AreEqual(ChunkedUploadStatus.BadRequest, result.Status);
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
}
