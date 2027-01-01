using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Models;
using starsky.foundation.database.Query;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;
using starsky.foundation.readmeta.Services;
using starsky.foundation.storage.Services;
using starsky.foundation.sync.SyncServices;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.sync.SyncServices;

/// <summary>
///     What happens with the trash tag when a file on disk changes and is synced
/// </summary>
[TestClass]
public sealed class SyncSingleFileTrashTagTest : DatabaseTest
{
	private const string OldHash = "THIS_IS_THE_OLD_HASH";

	private const string XmpWithTrashTag =
		"<x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
		"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
		"<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'>" +
		"<dc:subject><rdf:Bag><rdf:li>!delete!</rdf:li></rdf:Bag></dc:subject>" +
		"</rdf:Description></rdf:RDF></x:xmpmeta>";

	private async Task<FileIndexItem> AddAndSync(FileIndexItem dbItem, FakeIStorage storage,
		IMemoryCache? memoryCache = null)
	{
		var appSettings = new AppSettings();
		var query = new Query(DbContext, appSettings, scopeFactory, new FakeIWebLogger());
		await query.AddItemAsync(dbItem);

		var sync = new SyncSingleFile(appSettings, query, storage, memoryCache,
			new FakeIWebLogger());
		await sync.SingleFile(dbItem.FilePath!);

		// read without tracking: only what is really saved counts
		return await DbContext.FileIndex.AsNoTracking()
			.SingleAsync(p => p.FilePath == dbItem.FilePath);
	}

	private static FakeIStorage Storage(string filePath, IEnumerable<byte> bytes)
	{
		return new FakeIStorage(["/"], [filePath],
			new List<byte[]> { bytes.ToArray() },
			new List<DateTime> { new(2020, 02, 02, 01, 01, 01, DateTimeKind.Local) });
	}

	private static async Task<string> Hash(FakeIStorage storage, string filePath)
	{
		var (fileHash, _) = await new FileHash(storage, new FakeIWebLogger())
			.GetHashCodeAsync(filePath, ExtensionRolesHelper.ImageFormat.jpg);
		return fileHash;
	}

	[TestMethod]
	[DataRow("!delete!", "")]
	[DataRow("!delete!, keep", "keep")]
	public async Task ChangedContentWithoutTag_RemovesTrashTag_AndSavesHash(string dbTags,
		string expectedTags)
	{
		var storage = Storage("/test.jpg", CreateAnImageNoExif.Bytes);

		var result = await AddAndSync(
			new FileIndexItem("/test.jpg") { Tags = dbTags, FileHash = OldHash }, storage);

		Assert.AreEqual(expectedTags, result.Tags);
		Assert.AreEqual(await Hash(storage, "/test.jpg"), result.FileHash);
	}

	[TestMethod]
	public async Task ChangedContentWithoutTag_IgnoresCachedMetadata()
	{
		var memoryCache = new MemoryCache(new MemoryCacheOptions());
		await new ReadMeta(Storage("/test.jpg", CreateAnImageStatusDeleted.Bytes),
				new AppSettings(), memoryCache, new FakeIWebLogger())
			.ReadExifAndXmpFromFileAsync("/test.jpg");

		var result = await AddAndSync(
			new FileIndexItem("/test.jpg") { Tags = "!delete!", FileHash = OldHash },
			Storage("/test.jpg", CreateAnImageNoExif.Bytes), memoryCache);

		Assert.AreEqual(string.Empty, result.Tags);
	}

	[TestMethod]
	public async Task ChangedContentWithTagInFile_StaysInTrash()
	{
		var storage = Storage("/test.jpg", CreateAnImageStatusDeleted.Bytes);

		var result = await AddAndSync(
			new FileIndexItem("/test.jpg") { Tags = "!delete!", FileHash = OldHash }, storage);

		Assert.Contains(TrashKeyword.TrashKeywordString, result.Tags!);
		Assert.AreEqual(await Hash(storage, "/test.jpg"), result.FileHash);
	}

	[TestMethod]
	public async Task ChangedContentWithTagInXmpSidecar_StaysInTrash()
	{
		var storage = new FakeIStorage(["/"], ["/test.dng", "/test.xmp"],
			new List<byte[]>
			{
				CreateAnImageNoExif.Bytes.ToArray(), Encoding.UTF8.GetBytes(XmpWithTrashTag)
			});

		var result = await AddAndSync(
			new FileIndexItem("/test.dng") { Tags = "!delete!", FileHash = OldHash }, storage);

		Assert.AreEqual(TrashKeyword.TrashKeywordString, result.Tags);
		Assert.AreEqual(await Hash(storage, "/test.dng"), result.FileHash);
	}

	/// <summary>
	///     ExifTool does not support this type, so the database is the only place for the tag
	/// </summary>
	[TestMethod]
	public async Task ChangedContent_FileTypeWithoutWritableTags_StaysInTrash()
	{
		var storage = Storage("/test.gpx", CreateAnGpx.Bytes);

		var result = await AddAndSync(
			new FileIndexItem("/test.gpx") { Tags = "!delete!", FileHash = OldHash }, storage);

		Assert.AreEqual(TrashKeyword.TrashKeywordString, result.Tags);
		Assert.AreNotEqual(OldHash, result.FileHash);
	}

	[TestMethod]
	[DataRow("/trashtag_sidecar.mp3")]
	[DataRow("/trashtag_sidecar.wav")]
	[DataRow("/trashtag_sidecar.mts")]
	[DataRow("/trashtag_sidecar.aac")]
	[DataRow("/trashtag_sidecar.mjpeg")]
	public async Task ChangedContent_SidecarTypeWithoutTag_RemovesTrashTag(string filePath)
	{
		var storage = Storage(filePath, CreateAnImageNoExif.Bytes);

		var result = await AddAndSync(
			new FileIndexItem(filePath) { Tags = "!delete!", FileHash = OldHash }, storage);

		Assert.AreEqual(string.Empty, result.Tags);
	}

	[TestMethod]
	public async Task ChangedContent_AudioWithTagInXmpSidecar_StaysInTrash()
	{
		var storage = new FakeIStorage(["/"], ["/test.mp3", "/test.xmp"],
			new List<byte[]>
			{
				CreateAnImageNoExif.Bytes.ToArray(), Encoding.UTF8.GetBytes(XmpWithTrashTag)
			});

		var result = await AddAndSync(
			new FileIndexItem("/test.mp3") { Tags = "!delete!", FileHash = OldHash }, storage);

		Assert.AreEqual(TrashKeyword.TrashKeywordString, result.Tags);
	}

	[TestMethod]
	[DataRow("/shared_a.dng", "", "!delete!", "")]
	[DataRow("/shared_b.dng", "!delete!", "!delete!", "!delete!")]
	[DataRow("/shared_c.dng", "", "holiday", "!delete!")]
	public async Task ChangedContent_SidecarSharedWithNeighbour(string filePath, string dbTags,
		string neighbourTags, string expectedTags)
	{
		var neighbour = filePath.Replace(".dng", ".heic");
		var storage = new FakeIStorage(["/"],
			[filePath, filePath.Replace(".dng", ".xmp"), neighbour],
			new List<byte[]>
			{
				CreateAnImageNoExif.Bytes.ToArray(),
				Encoding.UTF8.GetBytes(XmpWithTrashTag),
				CreateAnImageNoExif.Bytes.ToArray()
			});
		await new Query(DbContext, new AppSettings(), scopeFactory, new FakeIWebLogger())
			.AddItemAsync(new FileIndexItem(neighbour) { Tags = neighbourTags });

		var result = await AddAndSync(
			new FileIndexItem(filePath) { Tags = dbTags, FileHash = OldHash }, storage);

		Assert.AreEqual(expectedTags, result.Tags);
	}

	/// <summary>
	///     Older versions saved a random hash when hashing failed
	/// </summary>
	[TestMethod]
	public async Task GeneratedPreviousHash_StaysInTrash_AndSavesRealHash()
	{
		var storage = Storage("/test.jpg", CreateAnImageNoExif.Bytes);

		var result = await AddAndSync(
			new FileIndexItem("/test.jpg")
			{
				Tags = "!delete!",
				FileHash = "RANDOM" + FileHash.GeneratedPostFix
			}, storage);

		Assert.AreEqual(TrashKeyword.TrashKeywordString, result.Tags);
		Assert.AreEqual(await Hash(storage, "/test.jpg"), result.FileHash);
	}

	[TestMethod]
	public async Task SameContent_StaysInTrash()
	{
		var storage = Storage("/test.jpg", CreateAnImageNoExif.Bytes);

		var result = await AddAndSync(
			new FileIndexItem("/test.jpg")
			{
				Tags = "!delete!",
				FileHash = await Hash(storage, "/test.jpg")
			}, storage);

		Assert.AreEqual(TrashKeyword.TrashKeywordString, result.Tags);
	}

	/// <summary>
	///     Without a stored hash there is no way to tell that the content changed
	/// </summary>
	[TestMethod]
	public async Task UnknownPreviousContent_StaysInTrash()
	{
		var storage = Storage("/test.jpg", CreateAnImageNoExif.Bytes);

		var result = await AddAndSync(
			new FileIndexItem("/test.jpg") { Tags = "!delete!" }, storage);

		Assert.AreEqual(TrashKeyword.TrashKeywordString, result.Tags);
		// saved, so a next change can be detected
		Assert.AreEqual(await Hash(storage, "/test.jpg"), result.FileHash);
	}
}
