using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Models;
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
        BrowserSession Session,
        FakeBrowserSurface Browser,
        FakeWindowManager Windows,
        FakeDialogService Dialogs,
        FakeExternalLauncher Launcher);

    private static Sut Create(string route = "?f=/photos", string baseUrl = BaseUrl)
    {
        var session = new BrowserSession(baseUrl);
        var browser = new FakeBrowserSurface();
        var windows = new FakeWindowManager();
        var dialogs = new FakeDialogService();
        var launcher = new FakeExternalLauncher();
        var menu = MenuFactory.Create(session, dialogs, launcher);
        var vm = new MainWindowViewModel(
            new MainWindowInit(baseUrl, route, new SavedWindowState()),
            session, menu, windows, dialogs, launcher,
            NullLogger<MainWindowViewModel>.Instance);
        vm.AttachBrowser(browser);
        return new Sut(vm, session, browser, windows, dialogs, launcher);
    }

    [TestMethod]
    public void AttachBrowser_SharesBrowserWithMenus()
    {
        var sut = Create();

        Assert.AreSame(sut.Browser, sut.Session.Surface);
    }

    [TestMethod]
    public void InitialValues_ComeFromInit()
    {
        var sut = Create(route: "?f=/x");

        Assert.AreEqual(BaseUrl, sut.ViewModel.BaseUrl);
        Assert.AreEqual("?f=/x", sut.ViewModel.CurrentRoute);
        Assert.IsNotNull(sut.ViewModel.Menu);
    }

    [TestMethod]
    public void OnBrowserReady_NavigatesToBaseUrlPlusRoute()
    {
        var sut = Create();

        sut.ViewModel.OnBrowserReady();

        Assert.AreSequenceEqual(["http://localhost:5000?f=/photos"], sut.Browser.Navigated);
    }

    [TestMethod]
    public void OnBrowserInitializationFailed_ShowsErrorWithReason()
    {
        var sut = Create();

        sut.ViewModel.OnBrowserInitializationFailed(new InvalidOperationException("no runtime"));

        Assert.AreEqual("Failed to initialize WebView2:\nno runtime", sut.Dialogs.Errors.Single());
    }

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
        Assert.AreSequenceEqual(["https://example.com/page"], sut.Launcher.Opened);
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
    public void OnBrowserReady_WithoutSurface_DoesNothing()
    {
        var sut = Create();
        sut.Session.Surface = null;

        sut.ViewModel.OnBrowserReady();

        Assert.IsEmpty(sut.Browser.Navigated);
    }

    [TestMethod]
    public void OnNewWindowRequested_NotAnAbsoluteUri_OpensSystemLauncher()
    {
        var sut = Create();

        sut.ViewModel.OnNewWindowRequested("not a uri");

        Assert.IsEmpty(sut.Windows.Opened);
        Assert.AreSequenceEqual(["not a uri"], sut.Launcher.Opened);
    }

    [TestMethod]
    public void OnNewWindowRequested_External_OpensSystemBrowser()
    {
        var sut = Create();

        sut.ViewModel.OnNewWindowRequested("https://example.com/");

        Assert.IsEmpty(sut.Windows.Opened);
        Assert.AreSequenceEqual(["https://example.com/"], sut.Launcher.Opened);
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
}
