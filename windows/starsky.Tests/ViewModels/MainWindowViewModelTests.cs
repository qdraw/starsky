using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using starsky.Tests.Helpers;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class MainWindowViewModelTests
{
    private const string BaseUrl = "http://localhost:5000";

    private sealed record Sut(
        MainWindowViewModel ViewModel,
        FakeBrowserSurface Browser,
        FakeWindowManager Windows,
        FakeDialogService Dialogs,
        FakeExternalLauncher Launcher,
        FakeUpdateService Updates,
        FakeFileEditService FileEdit);

    private static Sut Create(Action<DesktopSettings>? configure = null, string route = "?f=/photos",
        string baseUrl = BaseUrl)
    {
        var browser = new FakeBrowserSurface();
        var windows = new FakeWindowManager();
        var dialogs = new FakeDialogService();
        var launcher = new FakeExternalLauncher();
        var updates = new FakeUpdateService();
        var fileEdit = new FakeFileEditService();
        var vm = new MainWindowViewModel(
            new MainWindowInit(baseUrl, route, new SavedWindowState()),
            TestSettings.Create(configure),
            windows,
            fileEdit,
            updates,
            dialogs,
            launcher,
            new MountWatcherMenuViewModel(new FakeMountWatcherLifecycle(), dialogs),
            NullLogger<MainWindowViewModel>.Instance);
        vm.AttachBrowser(browser);
        return new Sut(vm, browser, windows, dialogs, launcher, updates, fileEdit);
    }

    // ── Browser lifecycle ─────────────────────────────────────────────────────

    [TestMethod]
    public void OnBrowserReady_NavigatesToBaseUrlPlusRoute()
    {
        var sut = Create();

        sut.ViewModel.OnBrowserReady();

        Assert.AreSequenceEqual(new[] { "http://localhost:5000?f=/photos" }, sut.Browser.Navigated);
    }

    [TestMethod]
    public void OnBrowserInitializationFailed_ShowsErrorWithReason()
    {
        var sut = Create();

        sut.ViewModel.OnBrowserInitializationFailed(new InvalidOperationException("no runtime"));

        Assert.AreEqual("Failed to initialize WebView2:\nno runtime", sut.Dialogs.Errors.Single());
    }

    [TestMethod]
    public void InitialValues_ComeFromInit()
    {
        var sut = Create(route: "?f=/x");

        Assert.AreEqual(BaseUrl, sut.ViewModel.BaseUrl);
        Assert.AreEqual("?f=/x", sut.ViewModel.CurrentRoute);
    }

    // ── Navigation rules ──────────────────────────────────────────────────────

    [TestMethod]
    public void OnNavigationStarting_SameOrigin_Allows()
    {
        var sut = Create();

        Assert.IsTrue(sut.ViewModel.OnNavigationStarting("http://localhost:5000/starsky?f=/a"));
        Assert.IsEmpty(sut.Launcher.Opened);
    }

    [TestMethod]
    public void OnNavigationStarting_ExternalSite_CancelsAndOpensSystemBrowser()
    {
        var sut = Create();

        var allowed = sut.ViewModel.OnNavigationStarting("https://example.com/page");

        Assert.IsFalse(allowed);
        Assert.AreSequenceEqual(new[] { "https://example.com/page" }, sut.Launcher.Opened);
    }

    [TestMethod]
    public void OnNavigationStarting_NotAnAbsoluteUri_Allows()
    {
        var sut = Create();

        Assert.IsTrue(sut.ViewModel.OnNavigationStarting("relative/path"));
        Assert.IsEmpty(sut.Launcher.Opened);
    }

    [TestMethod]
    public void OnNavigationStarting_RemoteBase_AllowsOnlyThatHost()
    {
        var sut = Create(baseUrl: "https://photos.example.com");

        Assert.IsTrue(sut.ViewModel.OnNavigationStarting("https://photos.example.com/x"));
        Assert.IsFalse(sut.ViewModel.OnNavigationStarting("https://evil.example.com/x"));
    }

    [TestMethod]
    public void OnSourceChanged_StoresRouteAndPersistsWindows()
    {
        var sut = Create();

        sut.ViewModel.OnSourceChanged("http://localhost:5000/starsky/?f=/2024#frag");

        Assert.AreEqual("/starsky/?f=/2024#frag", sut.ViewModel.CurrentRoute);
        Assert.AreEqual(1, sut.Windows.PersistCount);
    }

    [TestMethod]
    public void OnSourceChanged_InvalidUri_IsIgnored()
    {
        var sut = Create();

        sut.ViewModel.OnSourceChanged("not a uri");

        Assert.AreEqual("?f=/photos", sut.ViewModel.CurrentRoute);
        Assert.AreEqual(0, sut.Windows.PersistCount);
    }

    [TestMethod]
    public void OnNewWindowRequested_SameOrigin_OpensNewMainWindowAtRoute()
    {
        var sut = Create();

        sut.ViewModel.OnNewWindowRequested("http://localhost:5000/starsky/?f=/b");

        Assert.AreEqual("/starsky/?f=/b", sut.Windows.Opened.Single().Route);
        Assert.IsEmpty(sut.Launcher.Opened);
    }

    [TestMethod]
    public void OnNewWindowRequested_External_OpensSystemBrowser()
    {
        var sut = Create();

        sut.ViewModel.OnNewWindowRequested("https://example.com/");

        Assert.IsEmpty(sut.Windows.Opened);
        Assert.AreSequenceEqual(new[] { "https://example.com/" }, sut.Launcher.Opened);
    }

    // ── File menu ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void NewWindowCommand_OpensDefaultWindow()
    {
        var sut = Create();

        sut.ViewModel.NewWindowCommand.Execute(null);

        Assert.IsNull(sut.Windows.Opened.Single().Route);
    }

    [TestMethod]
    public void ReloadAllCommand_ReloadsAllWindows()
    {
        var sut = Create();

        sut.ViewModel.ReloadAllCommand.Execute(null);

        Assert.AreEqual(1, sut.Windows.ReloadAllCount);
    }

    [TestMethod]
    public async Task EditFile_LocalMode_ForwardsCtrlEToWebApp()
    {
        var sut = Create();

        await sut.ViewModel.EditFileCommand.ExecuteAsync();

        var script = sut.Browser.Scripts.Single();
        StringAssert.Contains(script, "key: 'e'");
        StringAssert.Contains(script, "ctrlKey: true");
        Assert.IsNull(sut.FileEdit.LastCall);
    }

    [TestMethod]
    public async Task EditFile_RemoteMode_PassesUrlAndCookiesToFileEditService()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote, baseUrl: "https://photos.example.com");
        sut.Browser.CurrentUrl = "https://photos.example.com/?f=/a.jpg";
        sut.Browser.CookieHeader = "a=b";

        await sut.ViewModel.EditFileCommand.ExecuteAsync();

        Assert.AreEqual(
            ("https://photos.example.com/?f=/a.jpg", "https://photos.example.com", (string?)"a=b"),
            sut.FileEdit.LastCall);
        Assert.IsEmpty(sut.Dialogs.Errors);
        Assert.IsEmpty(sut.Browser.Scripts);
    }

    [TestMethod]
    public async Task EditFile_RemoteMode_FailureIsShownToUser()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);
        sut.Browser.CurrentUrl = "https://photos.example.com/";
        sut.FileEdit.Result = FileEditResult.Fail("No file selected (no 'f' parameter in URL).");

        await sut.ViewModel.EditFileCommand.ExecuteAsync();

        Assert.AreEqual("No file selected (no 'f' parameter in URL).", sut.Dialogs.Errors.Single());
    }

    [TestMethod]
    public async Task EditFile_RemoteMode_NoCurrentUrl_DoesNothing()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);

        await sut.ViewModel.EditFileCommand.ExecuteAsync();

        Assert.IsNull(sut.FileEdit.LastCall);
        Assert.IsEmpty(sut.Dialogs.Errors);
    }

    [TestMethod]
    public async Task EditFile_RemoteMode_CookieLookupFails_ShowsError()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);
        sut.Browser.CurrentUrl = "https://photos.example.com/?f=/a.jpg";
        sut.Browser.CookieException = new InvalidOperationException("cookies unavailable");

        await sut.ViewModel.EditFileCommand.ExecuteAsync();

        Assert.AreEqual("Failed to open file:\ncookies unavailable", sut.Dialogs.Errors.Single());
    }

    // ── Settings / edit menus ─────────────────────────────────────────────────

    [TestMethod]
    public void ConnectionSettingsCommand_OpensSettingsDialog()
    {
        var sut = Create();

        sut.ViewModel.ConnectionSettingsCommand.Execute(null);

        Assert.AreEqual(1, sut.Dialogs.SettingsCount);
    }

    [TestMethod]
    public async Task AppSettingsCommand_ForwardsCtrlShiftKToWebApp()
    {
        var sut = Create();

        await sut.ViewModel.AppSettingsCommand.ExecuteAsync();

        var script = sut.Browser.Scripts.Single();
        StringAssert.Contains(script, "key: 'k'");
        StringAssert.Contains(script, "ctrlKey: true");
        StringAssert.Contains(script, "shiftKey: true");
    }

    [TestMethod]
    [DataRow("undo")]
    [DataRow("redo")]
    [DataRow("cut")]
    [DataRow("copy")]
    [DataRow("paste")]
    [DataRow("selectAll")]
    public async Task EditActionCommand_RunsExecCommand(string command)
    {
        var sut = Create();

        await sut.ViewModel.EditActionCommand.ExecuteAsync(command);

        Assert.AreEqual($"document.execCommand('{command}')", sut.Browser.Scripts.Single());
    }

    // ── View menu ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void ZoomInCommand_IncreasesZoomByQuarter()
    {
        var sut = Create();

        sut.ViewModel.ZoomInCommand.Execute(null);

        Assert.AreEqual(1.25, sut.Browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void ZoomOutCommand_DecreasesZoom()
    {
        var sut = Create();

        sut.ViewModel.ZoomOutCommand.Execute(null);

        Assert.AreEqual(0.8, sut.Browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void Zoom_IsClampedToLimits()
    {
        var sut = Create();

        sut.Browser.ZoomFactor = 4.9;
        sut.ViewModel.ZoomInCommand.Execute(null);
        Assert.AreEqual(5.0, sut.Browser.ZoomFactor, 0.0001);

        sut.Browser.ZoomFactor = 0.26;
        sut.ViewModel.ZoomOutCommand.Execute(null);
        Assert.AreEqual(0.25, sut.Browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void ActualSizeCommand_ResetsZoom()
    {
        var sut = Create();
        sut.Browser.ZoomFactor = 3;

        sut.ViewModel.ActualSizeCommand.Execute(null);

        Assert.AreEqual(1.0, sut.Browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void ToggleFullScreenCommand_TogglesAndNotifies()
    {
        var sut = Create();
        var names = new List<string?>();
        sut.ViewModel.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        sut.ViewModel.ToggleFullScreenCommand.Execute(null);
        Assert.IsTrue(sut.ViewModel.IsFullScreen);

        sut.ViewModel.ToggleFullScreenCommand.Execute(null);
        Assert.IsFalse(sut.ViewModel.IsFullScreen);
        Assert.AreEqual(2, names.Count(n => n == nameof(MainWindowViewModel.IsFullScreen)));
    }

    [TestMethod]
    public void DevToolsCommand_OpensDevTools()
    {
        var sut = Create();

        sut.ViewModel.DevToolsCommand.Execute(null);

        Assert.AreEqual(1, sut.Browser.DevToolsCount);
    }

    [TestMethod]
    public void OpenInBrowserCommand_OpensCurrentPage()
    {
        var sut = Create();
        sut.Browser.CurrentUrl = "http://localhost:5000/?f=/a";

        sut.ViewModel.OpenInBrowserCommand.Execute(null);

        Assert.AreSequenceEqual(new[] { "http://localhost:5000/?f=/a" }, sut.Launcher.Opened);
    }

    [TestMethod]
    public void OpenInBrowserCommand_WithoutPage_DoesNothing()
    {
        var sut = Create();

        sut.ViewModel.OpenInBrowserCommand.Execute(null);

        Assert.IsEmpty(sut.Launcher.Opened);
    }

    [TestMethod]
    public void CloseWindowCommand_RequestsClose()
    {
        var sut = Create();
        var closed = 0;
        sut.ViewModel.CloseRequested += (_, _) => closed++;

        sut.ViewModel.CloseWindowCommand.Execute(null);

        Assert.AreEqual(1, closed);
    }

    // ── Help menu ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void DocumentationAndReleaseCommands_OpenTheirUrls()
    {
        var sut = Create();

        sut.ViewModel.DocumentationCommand.Execute(null);
        sut.ViewModel.ReleaseOverviewCommand.Execute(null);

        Assert.AreSequenceEqual(
            new[] { MainWindowViewModel.DocsUrl, MainWindowViewModel.ReleasesUrl }, sut.Launcher.Opened);
    }

    [TestMethod]
    public void AboutCommand_OpensAboutDialog()
    {
        var sut = Create();

        sut.ViewModel.AboutCommand.Execute(null);

        Assert.AreEqual(1, sut.Dialogs.AboutCount);
    }

    [TestMethod]
    public async Task CheckForUpdates_UpdateAvailable_OpensUpdateDialog()
    {
        var sut = Create();
        sut.Updates.CheckResult = true;

        await sut.ViewModel.CheckForUpdatesCommand.ExecuteAsync();

        Assert.AreEqual(1, sut.Dialogs.UpdateCount);
    }

    [TestMethod]
    public async Task CheckForUpdates_NoUpdate_ShowsLatestVersionMessage()
    {
        var sut = Create();

        await sut.ViewModel.CheckForUpdatesCommand.ExecuteAsync();

        Assert.AreEqual(0, sut.Dialogs.UpdateCount);
        Assert.AreEqual("You are running the latest version.", sut.Dialogs.Messages.Single().Message);
    }

    [TestMethod]
    public void IsUpdateMenuVisible_FollowsInstallState()
    {
        var sut = Create();
        Assert.IsFalse(sut.ViewModel.IsUpdateMenuVisible);

        sut.Updates.IsVelopackAvailable = true;

        Assert.IsTrue(sut.ViewModel.IsUpdateMenuVisible);
    }
}
