using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.import.Interfaces;
using starsky.foundation.mountwatch.MountWatcher.Interfaces;
using starsky.foundation.mountwatch.Services;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.mountwatch.Services;

[TestClass]
public sealed class MountWatcherCliTest
{
	public required TestContext TestContext { get; set; }

	private static MountWatcherCli CreateSut(
		FakeConsoleWrapper? console = null,
		FakeIWebLogger? logger = null,
		ICameraStorageDetector? mountDetector = null,
		IMountWatcherFactory? factory = null,
		FakeServiceInstaller? installer = null)
	{
		return new MountWatcherCli(
			new FakeIImport(new FakeSelectorStorage()),
			new AppSettings { TempFolder = "/temp" },
			console ?? new FakeConsoleWrapper([]),
			logger ?? new FakeIWebLogger(),
			mountDetector ?? new FakeCameraStorageDetector([]),
			factory ?? new FakeMountWatcherFactory(),
			installer ?? new FakeServiceInstaller());
	}

	private static MountWatcherCli CreateSut(
		Func<OSPlatform>? platformResolver,
		FakeConsoleWrapper? console = null,
		FakeIWebLogger? logger = null,
		ICameraStorageDetector? mountDetector = null,
		FakeMountWatcherFactory? factory = null,
		FakeServiceInstaller? installer = null)
	{
		return new MountWatcherCli(
			new FakeIImport(new FakeSelectorStorage()),
			new AppSettings { TempFolder = "/temp" },
			console ?? new FakeConsoleWrapper([]),
			logger ?? new FakeIWebLogger(),
			mountDetector ?? new FakeCameraStorageDetector([]),
			factory ?? new FakeMountWatcherFactory(),
			installer ?? new FakeServiceInstaller(),
			platformResolver);
	}

	[TestMethod]
	public async Task StartWatcher_NoArgs_ReturnsTrue()
	{
		var sut = CreateSut();
		var result = await sut.StartWatcher([]);
		Assert.IsTrue(result);
	}

	[TestMethod]
	public async Task StartWatcher_HelpArg_ShowsHelp_ReturnsTrue()
	{
		var console = new FakeConsoleWrapper([]);
		var sut = CreateSut(console);
		var result = await sut.StartWatcher(["--help"]);
		Assert.IsTrue(result);
		Assert.IsNotEmpty(console.WrittenLines);
	}

	[TestMethod]
	[Timeout(5000, CooperativeCancellation = true)]
	public async Task StartWatcher_VerboseOnly_ShowsHelp()
	{
		var console = new FakeConsoleWrapper([]);
		var sut = CreateSut(console);

		var result = await sut.StartWatcher(["--verbose"]);

		Assert.IsTrue(result);
		Assert.Contains("Starsky MountWatcher Cli ~ Help:", console.WrittenLines);
		Assert.Contains("Service setup:", console.WrittenLines);
	}

	[TestMethod]
	public async Task StartWatcher_Help_ShowsMacOSHelp_WhenPlatformIsOSX()
	{
		var console = new FakeConsoleWrapper([]);
		var sut = CreateSut(() => OSPlatform.OSX, console);
		var result = await sut.StartWatcher(["--help"]);
		Assert.IsTrue(result);
		// macOS specific help lines
		Assert.IsTrue(console.WrittenLines.Exists(l => l.Contains("macOS plist")));
		Assert.IsTrue(console.WrittenLines.Exists(l => l.Contains("Full Disk Access")));
	}

	[TestMethod]
	public async Task StartWatcher_Help_ShowsLinuxHelp_WhenPlatformIsLinux()
	{
		var console = new FakeConsoleWrapper([]);
		var sut = CreateSut(() => OSPlatform.Linux, console);
		var result = await sut.StartWatcher(["--help"]);
		Assert.IsTrue(result);
		// linux specific help lines
		Assert.IsTrue(console.WrittenLines.Exists(l => l.Contains("systemd:")));
	}

	[TestMethod]
	public async Task StartWatcher_Help_ShowsWindowsHelp_WhenPlatformIsWindows()
	{
		var console = new FakeConsoleWrapper([]);
		var sut = CreateSut(() => OSPlatform.Windows, console);
		var result = await sut.StartWatcher(["--help"]);
		Assert.IsTrue(result);
		// windows specific help lines
		Assert.IsTrue(console.WrittenLines.Exists(l => l.Contains("Windows Service")));
	}

	[TestMethod]
	public async Task StartWatcher_InstallArg_CallsInstaller()
	{
		var installer = new FakeServiceInstaller();
		var sut = CreateSut(installer: installer);
		var result = await sut.StartWatcher(["--install"]);
		Assert.IsTrue(result);
		Assert.HasCount(1, installer.InstalledPaths);
		// StopAsync is called before StartAsync to clear any stale launchd registration
		Assert.AreEqual(1, installer.StopCount);
		Assert.AreEqual(1, installer.StartCount);
	}

	[TestMethod]
	public async Task StartWatcher_InstallArg_ReturnsFalseWhenStartFails()
	{
		// Install succeeds but Start fails (e.g. launchctl load fails after Sparkle update).
		// The returned value must reflect the Start failure so the caller (macOS app shell)
		// receives a non-zero exit code and the user can see the mount watcher is not running.
		var installer = new FakeServiceInstaller { ReturnValue = true };
		installer.OverrideStartReturn = false;
		var sut = CreateSut(installer: installer);
		var result = await sut.StartWatcher(["--install"]);
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task StartWatcher_UninstallArg_CallsUninstaller()
	{
		var installer = new FakeServiceInstaller();
		var sut = CreateSut(installer: installer);
		var result = await sut.StartWatcher(["--uninstall"]);
		Assert.IsTrue(result);
		Assert.AreEqual(1, installer.UninstallCount);
	}

	[TestMethod]
	public async Task StartWatcher_StatusArg_WritesFalseFalse_ReturnsTrue()
	{
		var logger = new FakeIWebLogger();
		var installer = new FakeServiceInstaller(); // default: not installed, not running
		var sut = CreateSut(logger: logger, installer: installer);
		var result = await sut.StartWatcher(["--status"]);
		Assert.IsTrue(result);
		// Should print both installed and running states
		Assert.IsTrue(
			logger.TrackedInformation.Exists(l => l.Item2!.Contains("Service installed:")));
		Assert.IsTrue(logger.TrackedInformation.Exists(l => l.Item2!.Contains("Service running:")));
		// Default fake installer: no installed paths and no start calls -> both false
		Assert.IsTrue(
			logger.TrackedInformation.Exists(l => l.Item2!.Contains("Service installed: False")));
		Assert.IsTrue(
			logger.TrackedInformation.Exists(l => l.Item2!.Contains("Service running: False")));
	}

	[TestMethod]
	public async Task StartWatcher_StatusArg_WritesTrueTrue_WhenInstalledAndRunning()
	{
		var logger = new FakeIWebLogger();
		var installer = new FakeServiceInstaller();
		// simulate installed and running
		installer.InstalledPaths.Add("/usr/local/bin/starskymountwatchercli");
		await installer.StartAsync(); // increments StartCount => running

		var sut = CreateSut(logger: logger, installer: installer);
		var result = await sut.StartWatcher(["--status"]);
		Assert.IsTrue(result);
		Assert.IsTrue(
			logger.TrackedInformation.Exists(l => l.Item2!.Contains("Service installed: True")));
		Assert.IsTrue(
			logger.TrackedInformation.Exists(l => l.Item2!.Contains("Service running: True")));
	}

	[TestMethod]
	public async Task StartWatcher_InstallReturnsFalse_ReturnsFalse()
	{
		var installer = new FakeServiceInstaller { ReturnValue = false };
		var sut = CreateSut(installer: installer);
		var result = await sut.StartWatcher(["--install"]);
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task StartWatcher_RunWatcherStartThrows_LogsErrorAndReturnsFalse()
	{
		// Arrange
		var logger = new FakeIWebLogger();
		var factory = new ThrowingMountWatcherFactory();
		var sut = CreateSut(new FakeConsoleWrapper([]), logger,
			new FakeCameraStorageDetector([]), factory);

		// Act
		var result = await sut.StartWatcher([]);

		// Assert
		Assert.IsFalse(result);
		Assert.IsTrue(logger.TrackedExceptions.Exists(t =>
			t.Item2 != null && t.Item2.Contains("Mount watcher failed:")));
	}

	[TestMethod]
	public void NeedInstall_WithInstallArg_ReturnsTrue()
	{
		Assert.IsTrue(MountWatcherCli.NeedInstall(["--install"]));
	}

	[TestMethod]
	public void NeedInstall_WithoutInstallArg_ReturnsFalse()
	{
		Assert.IsFalse(MountWatcherCli.NeedInstall(["--verbose"]));
	}

	[TestMethod]
	public void NeedInstall_CaseInsensitive_ReturnsTrue()
	{
		Assert.IsTrue(MountWatcherCli.NeedInstall(["--INSTALL"]));
	}

	[TestMethod]
	public void NeedUninstall_WithUninstallArg_ReturnsTrue()
	{
		Assert.IsTrue(MountWatcherCli.NeedUninstall(["--uninstall"]));
	}

	[TestMethod]
	public void NeedStatus_WithUninstallArg_ReturnsTrue()
	{
		Assert.IsTrue(MountWatcherCli.NeedStatus(["--status"]));
	}

	[TestMethod]
	public void NeedUninstall_WithoutUninstallArg_ReturnsFalse()
	{
		Assert.IsFalse(MountWatcherCli.NeedUninstall(["--verbose"]));
	}

	[TestMethod]
	public void NormalizeMountPath_StripsTrailingSlash_ButKeepsRoot()
	{
		Assert.AreEqual("/Volumes/extreme2111",
			MountWatcherCli.NormalizeMountPath(" /Volumes/extreme2111/ "));
		Assert.AreEqual("/", MountWatcherCli.NormalizeMountPath("/"));
	}

	[TestMethod]
	public async Task OnMountDetected_WhenCameraStorage_InvokesImporter()
	{
		// Arrange: fake import that records calls
		var fakeImport = new FakeIImportForImportTest();
		const string mountPath = "/mnt/cam1";
		var sut = new MountWatcherCli(
			fakeImport,
			new AppSettings { TempFolder = "/temp" },
			new FakeConsoleWrapper([]),
			new FakeIWebLogger(),
			new FakeCameraStorageDetector([mountPath]),
			new FakeMountWatcherFactory(),
			new FakeServiceInstaller());

		// Act: trigger mount detected event and await handling completion
		sut.OnMountDetected(null,
			new MountDetectedEventArgs { MountPath = mountPath, DetectedAt = DateTime.Now });
		// Await the internal task responsible for handling the mount event to make the test deterministic
		if ( sut.LastHandleMountTask != null )
		{
			await sut.LastHandleMountTask;
		}

		// Assert
		Assert.IsNotEmpty(fakeImport.Calls, "Importer was not called");
		var first = fakeImport.Calls[0];
		Assert.Contains(p => p == mountPath, first.paths);
	}

	[TestMethod]
	public async Task OnMountDetected_WhenNotCameraStorage_LogsDebugAndDoesNotImport()
	{
		// Arrange: fake import that records calls and logger that records debug
		var fakeImport = new FakeIImportForImportTest();
		const string mountPath = "/mnt/cam2";
		var logger = new FakeIWebLogger();
		var sut = new MountWatcherCli(
			fakeImport,
			new AppSettings { TempFolder = "/temp" },
			new FakeConsoleWrapper([]),
			logger,
			new FakeCameraStorageDetector([]), // no paths => not a camera storage
			new FakeMountWatcherFactory(),
			new FakeServiceInstaller());

		// Act: trigger mount detected event and await handling completion
		sut.OnMountDetected(null,
			new MountDetectedEventArgs { MountPath = mountPath, DetectedAt = DateTime.Now });
		if ( sut.LastHandleMountTask != null )
		{
			await sut.LastHandleMountTask;
		}

		// Assert: importer not called and debug logged
		Assert.IsEmpty(fakeImport.Calls);
		Assert.IsTrue(logger.TrackedDebug.Exists(d =>
			d.Item2 != null &&
			d.Item2.Contains($"No camera storage found on {mountPath}")));
	}
}

internal sealed class ThrowingMountWatcherFactory : IMountWatcherFactory
{
	public IMountWatcher CreateMountWatcher()
	{
		return new FakeMountWatcherFactory.FakeMountWatcher(new Exception("start failed"));
	}
}
