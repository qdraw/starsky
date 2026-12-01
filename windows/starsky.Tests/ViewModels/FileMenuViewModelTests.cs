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
public class FileMenuViewModelTests
{
    private sealed record Sut(
        FileMenuViewModel ViewModel,
        FakeBrowserSurface Browser,
        FakeWindowManager Windows,
        FakeDialogService Dialogs,
        FakeFileEditService FileEdit);

    private static Sut Create(Action<DesktopSettings>? configure = null, string baseUrl = "http://localhost:5000")
    {
        var session = new BrowserSession(baseUrl);
        var browser = new FakeBrowserSurface();
        session.Surface = browser;
        var windows = new FakeWindowManager();
        var dialogs = new FakeDialogService();
        var fileEdit = new FakeFileEditService();
        var vm = new FileMenuViewModel(session, TestSettings.Create(configure), windows, fileEdit, dialogs,
            NullLogger<FileMenuViewModel>.Instance);
        return new Sut(vm, browser, windows, dialogs, fileEdit);
    }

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
        Assert.Contains("key: 'e'", script);
        Assert.Contains("ctrlKey: true", script);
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

    [TestMethod]
    public async Task EditFile_BeforeBrowserIsReady_DoesNothing()
    {
        var windows = new FakeWindowManager();
        var vm = new FileMenuViewModel(new BrowserSession("http://localhost:5000"), TestSettings.Create(), windows,
            new FakeFileEditService(), new FakeDialogService(), NullLogger<FileMenuViewModel>.Instance);

        await vm.EditFileCommand.ExecuteAsync();

        Assert.IsEmpty(windows.Opened);
    }
}
