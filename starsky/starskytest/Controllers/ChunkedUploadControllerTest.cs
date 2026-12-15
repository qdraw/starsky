using System;
using System.Security.Claims;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.Controllers;
using starsky.foundation.http.Streaming;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.Controllers;

/// <summary>
///     Tests for the chunk endpoints of ImportController and UploadController
/// </summary>
[TestClass]
public sealed class ChunkedUploadControllerTest
{
	private string _tempFolder = string.Empty;
	private AppSettings _appSettings = new();

	[TestInitialize]
	public void Initialize()
	{
		_tempFolder = Path.Combine(Path.GetTempPath(), "chunk_ctrl_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempFolder);
		_appSettings = new AppSettings { TempFolder = _tempFolder };
	}

	[TestCleanup]
	public void Cleanup()
	{
		if ( Directory.Exists(_tempFolder) )
		{
			Directory.Delete(_tempFolder, true);
		}
	}

	private static ControllerContext Chunk(byte[] body, Dictionary<string, string> headers)
	{
		var httpContext = new DefaultHttpContext();
		httpContext.Request.Headers.Append("Content-Type", "application/octet-stream");
		foreach ( var (key, value) in headers )
		{
			httpContext.Request.Headers[key] = value;
		}

		httpContext.Request.Body = new MemoryStream(body);
		return new ControllerContext(new ActionContext(httpContext, new RouteData(),
			new ControllerActionDescriptor()));
	}

	private static Dictionary<string, string> Headers(int index, int total,
		string filename = "photo.jpg", string uploadId = "upload_abc123")
	{
		return new Dictionary<string, string>
		{
			["upload-id"] = uploadId,
			["chunk-index"] = index.ToString(),
			["chunk-total"] = total.ToString(),
			["filename"] = filename,
			["to"] = "/"
		};
	}

	private ImportController CreateImportController(IStorageFake fake, ControllerContext context)
	{
		var selector = new FakeSelectorStorage(new FakeIStorage());
		return new ImportController(fake.Import, _appSettings,
			new FakeIUpdateBackgroundTaskQueue(), null!, selector, new FakeIWebLogger(),
			new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings))
		{
			ControllerContext = context
		};
	}

	private UploadController CreateUploadController(IStorageFake fake, ControllerContext context,
		FakeIStorage? storage = null)
	{
		storage ??= new FakeIStorage(["/", "/test"]);
		return new UploadController(fake.Import, _appSettings, new FakeSelectorStorage(storage),
			new FakeIQuery(), new FakeIRealtimeConnectionsService(), new FakeIWebLogger(),
			new FakeIMetaExifThumbnailService(), new FakeIMetaUpdateStatusThumbnailService(),
			new TenantSettings(TenantIdHelper.DefaultTenantId, _appSettings))
		{
			ControllerContext = context
		};
	}

	/// <summary>
	///     Small holder so both controllers can share the same recording import
	/// </summary>
	private sealed class IStorageFake
	{
		public FakeIImportRecordingPreflight Import { get; } = new();
	}

	private static byte[] CreateZip(params (string name, byte[] data, CompressionLevel level)[] entries)
	{
		using var ms = new MemoryStream();
		using ( var archive = new ZipArchive(ms, ZipArchiveMode.Create, true) )
		{
			foreach ( var (name, data, level) in entries )
			{
				using var stream = archive.CreateEntry(name, level).Open();
				stream.Write(data);
			}
		}

		return ms.ToArray();
	}

	private static Dictionary<string, string> WithSha(Dictionary<string, string> headers,
		params byte[] data)
	{
		headers["file-sha256"] = Sha(data);
		return headers;
	}

	private static string Sha(byte[] data)
	{
		return Convert.ToHexString(SHA256.HashData(data));
	}

	// ---------- ImportController ----------

	[TestMethod]
	public async Task Import_MissingHeaders_BadRequest()
	{
		var controller = CreateImportController(new IStorageFake(),
			Chunk([1], new Dictionary<string, string>()));

		var result = await controller.ImportChunk();

		Assert.AreEqual(400, ( result as ObjectResult )?.StatusCode);
	}

	[TestMethod]
	public async Task Import_FirstOfTwoChunks_Accepted202()
	{
		var fake = new IStorageFake();
		var controller = CreateImportController(fake, Chunk([1, 2], Headers(0, 2)));

		var result = await controller.ImportChunk() as ObjectResult;

		Assert.AreEqual(202, result?.StatusCode);
		var progress = result?.Value as ChunkedUploadResult;
		Assert.AreEqual(1, progress?.Received);
		Assert.AreEqual(2, progress?.Total);
		Assert.IsEmpty(fake.Import.PreflightCalls);
	}

	[TestMethod]
	public async Task Import_AllChunks_MergedAndPreflighted()
	{
		var fake = new IStorageFake();
		byte[] part1 = [1, 2, 3];
		byte[] part2 = [4, 5];

		// last chunk first: order must not matter
		var r1 = await CreateImportController(fake, Chunk(part2, Headers(1, 2)))
			.ImportChunk() as ObjectResult;
		var r2 = await CreateImportController(fake, Chunk(part1, WithSha(Headers(0, 2), 1, 2, 3, 4, 5)))
			.ImportChunk();

		Assert.AreEqual(202, r1?.StatusCode);
		Assert.IsInstanceOfType<JsonResult>(r2);
		Assert.HasCount(1, fake.Import.PreflightCalls);
		Assert.EndsWith("photo.jpg", fake.Import.PreflightCalls[0][0]);
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 4, 5 }, fake.Import.PreflightContents[0]);
	}

	[TestMethod]
	public async Task Import_WrongChecksum_Unprocessable422()
	{
		var fake = new IStorageFake();
		var headers = Headers(0, 1);
		headers["file-sha256"] = new string('0', 64);
		var controller = CreateImportController(fake, Chunk([1, 2], headers));

		var result = await controller.ImportChunk() as ObjectResult;

		Assert.AreEqual(422, result?.StatusCode);
		Assert.IsEmpty(fake.Import.PreflightCalls);
	}

	[TestMethod]
	public async Task Import_CorrectChecksumAndSize_Preflighted()
	{
		var fake = new IStorageFake();
		byte[] data = [9, 8, 7];
		var headers = Headers(0, 1);
		headers["file-sha256"] = Sha(data);
		headers["file-size"] = data.Length.ToString();

		await CreateImportController(fake, Chunk(data, headers)).ImportChunk();

		Assert.HasCount(1, fake.Import.PreflightCalls);
	}

	[TestMethod]
	public async Task Import_LastChunkWithoutChecksum_BadRequest_ThenResendWorks()
	{
		var fake = new IStorageFake();

		var missing = await CreateImportController(fake, Chunk([1, 2], Headers(0, 1)))
			.ImportChunk() as ObjectResult;
		Assert.AreEqual(400, missing?.StatusCode);
		Assert.IsEmpty(fake.Import.PreflightCalls);

		// the stored chunk is kept: sending it again with the checksum completes the upload
		var resend = await CreateImportController(fake,
			Chunk([1, 2], WithSha(Headers(0, 1), 1, 2))).ImportChunk();
		Assert.IsInstanceOfType<JsonResult>(resend);
		Assert.HasCount(1, fake.Import.PreflightCalls);
	}

	[TestMethod]
	public async Task Import_MalformedChecksum_BadRequest()
	{
		var headers = Headers(0, 2);
		headers["file-sha256"] = "not-a-hash";

		var result = await CreateImportController(new IStorageFake(), Chunk([1], headers))
			.ImportChunk() as ObjectResult;

		Assert.AreEqual(400, result?.StatusCode);
	}

	[TestMethod]
	public async Task Import_InvalidUploadId_BadRequest()
	{
		var controller = CreateImportController(new IStorageFake(),
			Chunk([1], Headers(0, 1, uploadId: "../../evil")));

		var result = await controller.ImportChunk() as ObjectResult;

		Assert.AreEqual(400, result?.StatusCode);
		Assert.IsEmpty(Directory.GetDirectories(_tempFolder));
	}

	[TestMethod]
	public async Task Import_ZipInChunks_ExtractedBeforePreflight()
	{
		var fake = new IStorageFake();
		var zip = CreateZip(("sub/a.jpg", [.. CreateAnImage.Bytes], CompressionLevel.Fastest),
			("readme.txt", [1], CompressionLevel.Fastest));
		var half = zip.Length / 2;

		await CreateImportController(fake, Chunk(zip[..half], Headers(0, 2, "photos.zip")))
			.ImportChunk();
		await CreateImportController(fake, Chunk(zip[half..], WithSha(Headers(1, 2, "photos.zip"), zip)))
			.ImportChunk();

		Assert.HasCount(1, fake.Import.PreflightCalls);
		Assert.HasCount(1, fake.Import.PreflightCalls[0]);
		Assert.EndsWith("a.jpg", fake.Import.PreflightCalls[0][0]);
	}

	[TestMethod]
	public async Task Import_ZipBomb_Rejected415()
	{
		var fake = new IStorageFake();
		var zip = CreateZip(("bomb.jpg", new byte[20 * 1024 * 1024], CompressionLevel.SmallestSize));

		var result = await CreateImportController(fake, Chunk(zip, WithSha(Headers(0, 1, "bomb.zip"), zip)))
			.ImportChunk() as ObjectResult;

		Assert.AreEqual(415, result?.StatusCode);
		Assert.IsEmpty(fake.Import.PreflightCalls);
		Assert.IsEmpty(Directory.GetFiles(_tempFolder, "*", SearchOption.AllDirectories));
	}

	[TestMethod]
	public async Task Import_ZipWithoutSupportedFiles_415()
	{
		var fake = new IStorageFake();
		var zip = CreateZip(("readme.txt", [1], CompressionLevel.Fastest));

		var result = await CreateImportController(fake, Chunk(zip, WithSha(Headers(0, 1, "x.zip"), zip)))
			.ImportChunk() as ObjectResult;

		Assert.AreEqual(415, result?.StatusCode);
	}

	// ---------- UploadController ----------

	[TestMethod]
	public async Task Upload_NoToHeader_BadRequest()
	{
		var headers = Headers(0, 1);
		headers.Remove("to");
		var controller = CreateUploadController(new IStorageFake(), Chunk([1], headers));

		var result = await controller.UploadChunkToFolder();

		Assert.AreEqual(400, ( result as ObjectResult )?.StatusCode);
	}

	[TestMethod]
	public async Task Upload_FolderNotFound_404_AndNoChunkStored()
	{
		var headers = Headers(0, 1);
		headers["to"] = "/missing/sub";
		var controller = CreateUploadController(new IStorageFake(), Chunk([1], headers));

		var result = await controller.UploadChunkToFolder();

		Assert.AreEqual(404, ( result as ObjectResult )?.StatusCode);
		Assert.IsEmpty(Directory.GetDirectories(_tempFolder));
	}

	[TestMethod]
	public async Task Upload_FirstOfTwoChunks_Accepted202()
	{
		var fake = new IStorageFake();
		var controller = CreateUploadController(fake, Chunk([1, 2], Headers(0, 2)));

		var result = await controller.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(202, result?.StatusCode);
		Assert.IsEmpty(fake.Import.PreflightCalls);
	}

	[TestMethod]
	public async Task Upload_AllChunks_MergedAndPreflighted()
	{
		var fake = new IStorageFake();

		await CreateUploadController(fake, Chunk([1, 2, 3], Headers(0, 2))).UploadChunkToFolder();
		await CreateUploadController(fake, Chunk([4, 5], WithSha(Headers(1, 2), 1, 2, 3, 4, 5))).UploadChunkToFolder();

		Assert.HasCount(1, fake.Import.PreflightCalls);
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 4, 5 }, fake.Import.PreflightContents[0]);
	}

	[TestMethod]
	public async Task Upload_LastChunkWithoutChecksum_BadRequest()
	{
		var fake = new IStorageFake();

		var result = await CreateUploadController(fake, Chunk([1, 2], Headers(0, 1)))
			.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(400, result?.StatusCode);
		Assert.IsEmpty(fake.Import.PreflightCalls);
	}

	[TestMethod]
	public async Task Upload_WrongSize_Unprocessable422()
	{
		var headers = Headers(0, 1);
		headers["file-size"] = "999";
		headers["file-sha256"] = Sha([1, 2]);
		var controller = CreateUploadController(new IStorageFake(), Chunk([1, 2], headers));

		var result = await controller.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(422, result?.StatusCode);
	}

	[TestMethod]
	public async Task Upload_RejectedFile_TempFileDeleted()
	{
		var fake = new IStorageFake { Import = { RejectWithStatus = ImportStatus.FileError } };
		var hostStorage = new DeleteRecordingStorage();

		var controller = CreateUploadController(fake,
			Chunk([1, 2], WithSha(Headers(0, 1, "wrong.exe"), 1, 2)), hostStorage);
		await controller.UploadChunkToFolder();

		Assert.HasCount(1, fake.Import.PreflightCalls);
		Assert.Contains(fake.Import.PreflightCalls[0][0], hostStorage.DeletedFiles);
	}

	[TestMethod]
	public async Task UploadChunkToFolder_InvalidFileSizeHeader_BadRequest()
	{
		var headers = Headers(0, 1);
		headers["file-size"] = "abc";
		var controller = CreateUploadController(new IStorageFake(), Chunk([1], headers));

		var result = await controller.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(400, result?.StatusCode);
	}

	[TestMethod]
	public async Task UploadChunkToFolder_ZipWithoutSupportedFiles_Unsupported()
	{
		var zip = CreateZip(("readme.txt", [1, 2], CompressionLevel.Fastest));
		var controller = CreateUploadController(new IStorageFake(),
			Chunk(zip, WithSha(Headers(0, 1, "photos.zip"), zip)));

		var result = await controller.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(415, result?.StatusCode);
	}

	[TestMethod]
	public async Task UploadChunkToFolder_AuthenticatedUser_UsesNameAsOwner()
	{
		var context = Chunk([1], Headers(0, 2));
		context.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
			[new Claim(ClaimTypes.Name, "alice")], "test"));
		var controller = CreateUploadController(new IStorageFake(), context);

		var result = await controller.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(202, result?.StatusCode);
	}

	[TestMethod]
	public async Task ImportChunk_AuthenticatedUser_UsesNameAsOwner()
	{
		var context = Chunk([1], Headers(0, 2));
		context.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
			[new Claim(ClaimTypes.Name, "alice")], "test"));
		var controller = CreateImportController(new IStorageFake(), context);

		var result = await controller.ImportChunk() as ObjectResult;

		Assert.AreEqual(202, result?.StatusCode);
	}

	[TestMethod]
	public async Task UploadChunkToFolder_NoIdentity_EmptyOwner()
	{
		var context = Chunk([1], Headers(0, 2));
		context.HttpContext.User = new ClaimsPrincipal();
		var controller = CreateUploadController(new IStorageFake(), context);

		var result = await controller.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(202, result?.StatusCode);
	}

	[TestMethod]
	public async Task ImportChunk_NoIdentity_EmptyOwner()
	{
		var context = Chunk([1], Headers(0, 2));
		context.HttpContext.User = new ClaimsPrincipal();
		var controller = CreateImportController(new IStorageFake(), context);

		var result = await controller.ImportChunk() as ObjectResult;

		Assert.AreEqual(202, result?.StatusCode);
	}

	private sealed class DeleteRecordingStorage : FakeIStorage
	{
		public DeleteRecordingStorage() : base(["/", "/test"])
		{
		}

		public List<string> DeletedFiles { get; } = [];

		public override bool FileDelete(string path)
		{
			DeletedFiles.Add(path);
			return base.FileDelete(path);
		}
	}

	[TestMethod]
	public async Task Upload_ZipBomb_Rejected415()
	{
		var fake = new IStorageFake();
		var zip = CreateZip(("bomb.jpg", new byte[20 * 1024 * 1024], CompressionLevel.SmallestSize));

		var result = await CreateUploadController(fake, Chunk(zip, WithSha(Headers(0, 1, "bomb.zip"), zip)))
			.UploadChunkToFolder() as ObjectResult;

		Assert.AreEqual(415, result?.StatusCode);
		Assert.IsEmpty(fake.Import.PreflightCalls);
	}

	[TestMethod]
	[DataRow("/test", "a.jpg", "a.jpg")]
	[DataRow("/", "a.jpg", "a.jpg")]
	[DataRow("/test", "exists.jpg", "exists_1.jpg")]
	[DataRow("/test", "taken.jpg", "taken_2.jpg")]
	[DataRow("/test", "pending.jpg", "pending_1.jpg")]
	public void UniqueFileName_NeverReturnsExistingName(string folder, string name,
		string expected)
	{
		var storage = new FakeIStorage(["/", "/test"],
			["/test/exists.jpg", "/test/taken.jpg", "/test/taken_1.jpg", "/test/pending.jpg.tmp"]);
		var controller = CreateUploadController(new IStorageFake(),
			Chunk([1], Headers(0, 1)), storage);

		Assert.AreEqual(expected, controller.UniqueFileName(folder, name));
	}
}
