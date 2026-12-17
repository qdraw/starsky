using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class ViewAndHelpMenuViewModelTests
{
    private static (ViewMenuViewModel Vm, FakeBrowserSurface Browser, FakeExternalLauncher Launcher) CreateView()
    {
        var session = new BrowserSession("http://localhost:5000");
        var browser = new FakeBrowserSurface();
        session.Surface = browser;
        var launcher = new FakeExternalLauncher();
        return (new ViewMenuViewModel(session, launcher), browser, launcher);
    }

    private static (HelpMenuViewModel Vm, FakeUpdateService Updates, FakeDialogService Dialogs, FakeExternalLauncher Launcher)
        CreateHelp()
    {
        var updates = new FakeUpdateService();
        var dialogs = new FakeDialogService();
        var launcher = new FakeExternalLauncher();
        return (new HelpMenuViewModel(updates, dialogs, launcher), updates, dialogs, launcher);
    }

    // ── View menu ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void ZoomInCommand_IncreasesZoomByQuarter()
    {
        var (vm, browser, _) = CreateView();

        vm.ZoomInCommand.Execute(null);

        Assert.AreEqual(1.25, browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void ZoomOutCommand_DecreasesZoom()
    {
        var (vm, browser, _) = CreateView();

        vm.ZoomOutCommand.Execute(null);

        Assert.AreEqual(0.8, browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void Zoom_IsClampedToLimits()
    {
        var (vm, browser, _) = CreateView();

        browser.ZoomFactor = 4.9;
        vm.ZoomInCommand.Execute(null);
        Assert.AreEqual(5.0, browser.ZoomFactor, 0.0001);

        browser.ZoomFactor = 0.26;
        vm.ZoomOutCommand.Execute(null);
        Assert.AreEqual(0.25, browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void ActualSizeCommand_ResetsZoom()
    {
        var (vm, browser, _) = CreateView();
        browser.ZoomFactor = 3;

        vm.ActualSizeCommand.Execute(null);

        Assert.AreEqual(1.0, browser.ZoomFactor, 0.0001);
    }

    [TestMethod]
    public void Zoom_BeforeBrowserIsReady_DoesNothing()
    {
        var launcher = new FakeExternalLauncher();
        var vm = new ViewMenuViewModel(new BrowserSession("http://localhost:5000"), launcher);

        vm.ZoomInCommand.Execute(null);
        vm.DevToolsCommand.Execute(null);
        vm.OpenInBrowserCommand.Execute(null);

        Assert.IsEmpty(launcher.Opened);
    }

    [TestMethod]
    public void ToggleFullScreenCommand_TogglesAndNotifies()
    {
        var (vm, _, _) = CreateView();
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.ToggleFullScreenCommand.Execute(null);
        Assert.IsTrue(vm.IsFullScreen);

        vm.ToggleFullScreenCommand.Execute(null);
        Assert.IsFalse(vm.IsFullScreen);
        Assert.AreEqual(2, names.Count(n => n == nameof(ViewMenuViewModel.IsFullScreen)));
    }

    [TestMethod]
    public void DevToolsCommand_OpensDevTools()
    {
        var (vm, browser, _) = CreateView();

        vm.DevToolsCommand.Execute(null);

        Assert.AreEqual(1, browser.DevToolsCount);
    }

    [TestMethod]
    public void OpenInBrowserCommand_OpensCurrentPage()
    {
        var (vm, browser, launcher) = CreateView();
        browser.CurrentUrl = "http://localhost:5000/?f=/a";

        vm.OpenInBrowserCommand.Execute(null);

        Assert.AreSequenceEqual(["http://localhost:5000/?f=/a"], launcher.Opened);
    }

    [TestMethod]
    public void OpenInBrowserCommand_WithoutPage_DoesNothing()
    {
        var (vm, _, launcher) = CreateView();

        vm.OpenInBrowserCommand.Execute(null);

        Assert.IsEmpty(launcher.Opened);
    }

    // ── Help menu ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void DocumentationAndReleaseCommands_OpenTheirUrls()
    {
        var (vm, _, _, launcher) = CreateHelp();

        vm.DocumentationCommand.Execute(null);
        vm.ReleaseOverviewCommand.Execute(null);

        Assert.AreSequenceEqual([HelpMenuViewModel.DocsUrl, HelpMenuViewModel.ReleasesUrl], launcher.Opened);
    }

    [TestMethod]
    public void DocumentationUrl_IsTheDocsSite()
    {
        Assert.AreEqual("https://docs.qdraw.nl/", HelpMenuViewModel.DocsUrl);
    }

    [TestMethod]
    public void AboutCommand_OpensAboutDialog()
    {
        var (vm, _, dialogs, _) = CreateHelp();

        vm.AboutCommand.Execute(null);

        Assert.AreEqual(1, dialogs.AboutCount);
    }

    [TestMethod]
    public async Task CheckForUpdates_UpdateAvailable_OpensUpdateDialog()
    {
        var (vm, updates, dialogs, _) = CreateHelp();
        updates.CheckResult = true;

        await vm.CheckForUpdatesCommand.ExecuteAsync();

        Assert.AreEqual(1, dialogs.UpdateCount);
    }

    [TestMethod]
    public async Task CheckForUpdates_NoUpdate_ShowsLatestVersionMessage()
    {
        var (vm, _, dialogs, _) = CreateHelp();

        await vm.CheckForUpdatesCommand.ExecuteAsync();

        Assert.AreEqual(0, dialogs.UpdateCount);
        Assert.AreEqual("You are running the latest version.", dialogs.Messages.Single().Message);
        Assert.AreEqual(MessageKind.Information, dialogs.Messages.Single().Kind);
    }

    [TestMethod]
    public void IsUpdateMenuVisible_FollowsInstallState()
    {
        var (vm, updates, _, _) = CreateHelp();
        Assert.IsFalse(vm.IsUpdateMenuVisible);

        updates.IsVelopackAvailable = true;

        Assert.IsTrue(vm.IsUpdateMenuVisible);
    }
}
