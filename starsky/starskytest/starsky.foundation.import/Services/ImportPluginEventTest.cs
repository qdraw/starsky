using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Helpers;
using starsky.foundation.database.Import;
using starsky.foundation.database.Models;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Query;
using starsky.foundation.import.Models;
using starsky.foundation.import.Services;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Services;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.import.Services;

/// <summary>
///     The import is the 'completion point' for photo.imported.v1: a plugin problem must never
///     change the outcome of an import
/// </summary>
[TestClass]
public sealed class ImportPluginEventTest
{
	private readonly AppSettings _appSettings;
	private readonly IQuery _query;

	public ImportPluginEventTest()
	{
		var provider = new ServiceCollection().AddMemoryCache();
		_appSettings = new AppSettings
		{
			DatabaseType = AppSettings.DatabaseTypeList.InMemoryDatabase
		};
		provider.AddSingleton(_appSettings);
		new SetupDatabaseTypes(_appSettings, provider).BuilderDb();
		provider.AddScoped<IQuery, Query>();
		provider.AddScoped<IImportQuery, ImportQuery>();
		provider.AddScoped<IWebLogger, FakeIWebLogger>();
		_query = provider.BuildServiceProvider().GetRequiredService<IQuery>();
	}

	private Import CreateImport(FakeIStorage storage, FakeIPluginEventPublisher? publisher)
	{
		return new Import(new FakeSelectorStorage(storage), _appSettings,
			new FakeIImportQuery(), new FakeExifTool(storage, _appSettings), _query,
			new FakeConsoleWrapper(), new FakeIMetaExifThumbnailService(), new FakeIWebLogger(),
			new FakeIThumbnailQuery(), new FakeIReverseGeoCodeService(), new FakeMemoryCache(),
			pluginEventPublisher: publisher);
	}

	private static FakeIStorage Storage()
	{
		return new FakeIStorage(["/"], ["/test.jpg"],
			new List<byte[]> { CreateAnImage.Bytes.ToArray() });
	}

	[TestMethod]
	public async Task Importer_PublishesEventWithMetadataAfterImport()
	{
		var publisher = new FakeIPluginEventPublisher();

		var result = await CreateImport(Storage(), publisher)
			.Importer(["/test.jpg"], new ImportSettingsModel());

		Assert.AreEqual(ImportStatus.Ok, result[0].Status);
		Assert.AreEqual(1, publisher.Published.Count);
		var published = publisher.Published[0]!;
		Assert.AreEqual(result[0].FilePath, published.FilePath);
		Assert.IsFalse(string.IsNullOrEmpty(published.FileHash));
		await _query.RemoveItemAsync(( await _query.GetObjectByFilePathAsync(result[0].FilePath!) )!);
	}

	[TestMethod]
	public async Task Importer_PublisherThrows_ImportStillSucceeds()
	{
		var publisher = new FakeIPluginEventPublisher { Throw = true };

		var result = await CreateImport(Storage(), publisher)
			.Importer(["/test.jpg"], new ImportSettingsModel());

		Assert.AreEqual(1, publisher.Published.Count);
		Assert.AreEqual(ImportStatus.Ok, result[0].Status);
		// the photo is in the database: nothing was undone
		var inDb = await _query.GetObjectByFilePathAsync(result[0].FilePath!);
		Assert.IsNotNull(inDb);
		await _query.RemoveItemAsync(inDb);
	}

	[TestMethod]
	public async Task Importer_NoPublisher_Works()
	{
		var result = await CreateImport(Storage(), null)
			.Importer(["/test.jpg"], new ImportSettingsModel());

		Assert.AreEqual(ImportStatus.Ok, result[0].Status);
		await _query.RemoveItemAsync(( await _query.GetObjectByFilePathAsync(result[0].FilePath!) )!);
	}

	[TestMethod]
	public async Task Importer_NotIndexMode_DoesNotPublish()
	{
		var publisher = new FakeIPluginEventPublisher();

		await CreateImport(Storage(), publisher)
			.Importer(["/test.jpg"], new ImportSettingsModel { IndexMode = false });

		Assert.AreEqual(0, publisher.Published.Count);
	}

	[TestMethod]
	public async Task Importer_FileAlreadyImported_DoesNotPublish()
	{
		var publisher = new FakeIPluginEventPublisher();
		var storage = Storage();
		var hash = new FileHash(storage, new FakeIWebLogger())
			.GetHashCode("/test.jpg", ExtensionRolesHelper.ImageFormat.jpg).Key;
		var import = new Import(new FakeSelectorStorage(storage), _appSettings,
			new FakeIImportQuery([hash]), new FakeExifTool(storage, _appSettings), _query,
			new FakeConsoleWrapper(), new FakeIMetaExifThumbnailService(), new FakeIWebLogger(),
			new FakeIThumbnailQuery(), new FakeIReverseGeoCodeService(), new FakeMemoryCache(),
			pluginEventPublisher: publisher);

		var result = await import.Importer(["/test.jpg"], new ImportSettingsModel());

		Assert.AreEqual(ImportStatus.IgnoredAlreadyImported, result[0].Status);
		Assert.AreEqual(0, publisher.Published.Count);
	}
}
