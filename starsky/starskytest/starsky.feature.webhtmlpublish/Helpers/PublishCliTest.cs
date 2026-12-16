using starsky.foundation.platform.Tenancy;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.feature.webhtmlpublish.Helpers;
using starsky.foundation.platform.Models;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.webhtmlpublish.Helpers;

[TestClass]
public sealed class PublishCliTest
{
	[TestMethod]
	public async Task Publisher_Help()
	{
		var console = new FakeConsoleWrapper();

		await new PublishCli(new FakeSelectorStorage(), new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			new AppSettings(), console, new FakeIWebLogger()).Publisher([
			"-h"
		]);

		Assert.IsTrue(console.WrittenLines.FirstOrDefault()
			?.Contains("Starsky WebHtml Cli ~ Help:"));
		Assert.IsTrue(console.WrittenLines.LastOrDefault()
			?.Contains("  use -v -help to show settings: "));
	}

	[TestMethod]
	public async Task Publisher_Default()
	{
		var console = new FakeConsoleWrapper();
		await new PublishCli(new FakeSelectorStorage(), new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			new AppSettings(), console, new FakeIWebLogger()).Publisher([
			""
		]);

		Assert.IsTrue(console.WrittenLines.FirstOrDefault()
			?.Contains("Please use the -p to add a path first"));
	}

	[TestMethod]
	public async Task Publisher_PathArg()
	{
		var console = new FakeConsoleWrapper();
		await new PublishCli(new FakeSelectorStorage(), new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			new AppSettings(), console, new FakeIWebLogger()).Publisher([
			"-p"
		]);

		Assert.IsTrue(console.WrittenLines.LastOrDefault()?.Contains("is not found"));
	}

	[TestMethod]
	public async Task Publisher_NoSettingsFileInFolder()
	{
		var console = new FakeConsoleWrapper();
		var fakeSelectorStorage =
			new FakeSelectorStorage(new FakeIStorage(["/test"]));

		await new PublishCli(fakeSelectorStorage, new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			new AppSettings(), console, new FakeIWebLogger()).Publisher([
			"-p", "/test"
		]);

		Assert.IsTrue(console.WrittenLines.LastOrDefault()?.Contains("done"));
	}

	[TestMethod]
	public async Task Publisher_WarnWhenAlreadyRun()
	{
		var console = new FakeConsoleWrapper();
		var fakeSelectorStorage = new FakeSelectorStorage(new FakeIStorage(
			[Path.DirectorySeparatorChar + "test"],
			[
				$"{Path.DirectorySeparatorChar}test{Path.DirectorySeparatorChar}_settings.json"
			]));

		await new PublishCli(fakeSelectorStorage, new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			new AppSettings(), console, new FakeIWebLogger()).Publisher([
			"-p", Path.DirectorySeparatorChar + "test"
		]);

		// says something that settings json already has written
		Assert.IsTrue(console.WrittenLines.LastOrDefault()?.Contains("_settings.json"));
	}

	[TestMethod]
	public async Task Publisher_RunningDifferentProfile()
	{
		var console = new FakeConsoleWrapper();
		var fakeSelectorStorage = new FakeSelectorStorage(new FakeIStorage(
			[Path.DirectorySeparatorChar + "test"],
			[]));

		var appSettings = new AppSettings
		{
			PublishProfiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
			{
				{
					"test1", [
						new() { Path = Path.DirectorySeparatorChar + "test" }
					]
				},
				{
					"test2", [
						new() { Path = Path.DirectorySeparatorChar + "test" }
					]
				}
			}
		};
		await new PublishCli(fakeSelectorStorage, new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			appSettings, console, new FakeIWebLogger()).Publisher([
			"-p", Path.DirectorySeparatorChar + "test",
			"--profile", "test2"
		]);

		Assert.IsTrue(console.WrittenLines.Exists(p => p.Contains("Running profile: test2")));
		Assert.IsTrue(console.WrittenLines.LastOrDefault()?.Contains("done"));
	}

	[TestMethod]
	public async Task Publisher_RunningNotFoundProfile()
	{
		var console = new FakeConsoleWrapper();
		var fakeSelectorStorage = new FakeSelectorStorage(new FakeIStorage(
			[Path.DirectorySeparatorChar + "test"],
			[]));

		var appSettings = new AppSettings
		{
			PublishProfiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
			{
				{
					"test1", [
						new() { Path = Path.DirectorySeparatorChar + "test" }
					]
				},
				{
					"test2", [
						new() { Path = Path.DirectorySeparatorChar + "test" }
					]
				}
			}
		};
		await new PublishCli(fakeSelectorStorage, new FakeIPublishPreflight(),
			new FakeIWebHtmlPublishService(),
			appSettings, console, new FakeIWebLogger()).Publisher([
			"-p", Path.DirectorySeparatorChar + "test",
			"--profile", "not-found-profile"
		]);

		// defaults to first one
		Assert.IsTrue(console.WrittenLines.Exists(p =>
			p.Contains("Profile not found, uses default test1 use --profile to select one")));
		Assert.IsTrue(console.WrittenLines.LastOrDefault()?.Contains("done"));
	}

	private static readonly string TenantRoot =
		Path.Combine(Path.GetTempPath(), "starsky-publishcli-tenant");

	private static async Task<(FakeConsoleWrapper Console, FakeIWebHtmlPublishService Service)>
		RunTenant(string[] args, bool withTenantSettings = true)
	{
		var storage = new FakeIStorage(["/", "/album"],
			["/album/test.jpg", "/album/readme.txt"],
			new List<byte[]> { CreateAnImage.Bytes.ToArray(), System.Array.Empty<byte>() });
		var console = new FakeConsoleWrapper();
		var service = new FakeIWebHtmlPublishService();
		var appSettings = new AppSettings();
		TenantAmbient.Set("acme");
		try
		{
			await new PublishCli(new FakeSelectorStorage(storage), new FakeIPublishPreflight(),
				service, appSettings, console, new FakeIWebLogger(),
				withTenantSettings
					? TenantSettings.ForFolders("acme", appSettings,
						Path.Combine(TenantRoot, "storage"), Path.Combine(TenantRoot, "thumbs"),
						Path.Combine(TenantRoot, "temp"))
					: null).Publisher(args);
		}
		finally
		{
			TenantAmbient.Reset();
		}

		return ( console, service );
	}

	[TestMethod]
	public async Task Publisher_WithTenant_SubPath_CopiesToTheTempFolderOfTheTenant()
	{
		var originalStorageFolder = new AppSettings().StorageFolder;

		var (console, service) = await RunTenant(["-s", "/album", "-n", "test"]);

		Assert.HasCount(1, service.RenderCopyCalls);
		var call = service.RenderCopyCalls[0];
		Assert.AreEqual(Path.Combine(TenantRoot, "temp"),
			call.OutputFolder.TrimEnd(Path.DirectorySeparatorChar));
		// the files are the library of the tenant: copied, never moved
		Assert.IsFalse(call.MoveSourceFiles);
		Assert.HasCount(1, call.Items);
		Assert.AreEqual("/album/test.jpg", call.Items[0].FilePath);
		Assert.Contains("publish done", console.WrittenLines.Last());
		Assert.AreEqual(originalStorageFolder, new AppSettings().StorageFolder);
	}

	[TestMethod]
	public async Task Publisher_WithTenant_FullPathInTheStorage_WorksAsSubPath()
	{
		var (_, service) = await RunTenant(
			["-p", Path.Combine(TenantRoot, "storage", "album"), "-n", "test"]);

		Assert.HasCount(1, service.RenderCopyCalls);
	}

	[TestMethod]
	public async Task Publisher_WithTenant_FullPathOutsideTheStorage_IsRefused()
	{
		var (console, service) = await RunTenant(
			["-p", Path.Combine(TenantRoot, "elsewhere"), "-n", "test"]);

		Assert.IsEmpty(service.RenderCopyCalls);
		Assert.Contains("is not in the storage folder of tenant 'acme'",
			console.WrittenLines.Last());
	}

	[TestMethod]
	public async Task Publisher_WithTenant_NoSubPath_AsksForOne()
	{
		var (console, service) = await RunTenant([]);

		Assert.IsEmpty(service.RenderCopyCalls);
		Assert.Contains("-s", console.WrittenLines.Last());
	}

	[TestMethod]
	public async Task Publisher_WithTenant_SubPathNotFound()
	{
		var (console, service) = await RunTenant(["-s", "/missing"]);

		Assert.IsEmpty(service.RenderCopyCalls);
		Assert.Contains("acme:/missing", console.WrittenLines.Last());
	}

	[TestMethod]
	public async Task Publisher_WithTenant_WithoutTenantSettings_IsRefused()
	{
		var (console, service) = await RunTenant(["-s", "/album"], false);

		Assert.IsEmpty(service.RenderCopyCalls);
		Assert.Contains("--tenant is not supported", console.WrittenLines.Last());
	}
}
