using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class EditAndSettingsMenuViewModelTests
{
    private static (BrowserSession Session, FakeBrowserSurface Browser) CreateSession()
    {
        var session = new BrowserSession("http://localhost:5000");
        var browser = new FakeBrowserSurface();
        session.Surface = browser;
        return (session, browser);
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
        var (session, browser) = CreateSession();
        var vm = new EditMenuViewModel(session);

        await vm.EditActionCommand.ExecuteAsync(command);

        Assert.AreEqual($"document.execCommand('{command}')", browser.Scripts.Single());
    }

    [TestMethod]
    public async Task EditActionCommand_BeforeBrowserIsReady_DoesNothing()
    {
        var vm = new EditMenuViewModel(new BrowserSession("http://localhost:5000"));

        await vm.EditActionCommand.ExecuteAsync("undo");

        Assert.IsFalse(vm.EditActionCommand.IsRunning);
        Assert.IsTrue(vm.EditActionCommand.CanExecute("undo"));
    }

    [TestMethod]
    public void ConnectionSettingsCommand_OpensSettingsDialog()
    {
        var (session, _) = CreateSession();
        var dialogs = new FakeDialogService();
        var vm = new SettingsMenuViewModel(session, dialogs,
            new MountWatcherMenuViewModel(new FakeMountWatcherLifecycle(), dialogs));

        vm.ConnectionSettingsCommand.Execute(null);

        Assert.AreEqual(1, dialogs.SettingsCount);
    }

    [TestMethod]
    public async Task AppSettingsCommand_ForwardsCtrlShiftKToWebApp()
    {
        var (session, browser) = CreateSession();
        var dialogs = new FakeDialogService();
        var vm = new SettingsMenuViewModel(session, dialogs,
            new MountWatcherMenuViewModel(new FakeMountWatcherLifecycle(), dialogs));

        await vm.AppSettingsCommand.ExecuteAsync();

        var script = browser.Scripts.Single();
        Assert.Contains("key: 'k'", script);
        Assert.Contains("ctrlKey: true", script);
        Assert.Contains("shiftKey: true", script);
    }

    [TestMethod]
    public void SettingsMenu_ExposesMountWatcherMenu()
    {
        var (session, _) = CreateSession();
        var dialogs = new FakeDialogService();
        var mountWatcher = new MountWatcherMenuViewModel(new FakeMountWatcherLifecycle(), dialogs);

        var vm = new SettingsMenuViewModel(session, dialogs, mountWatcher);

        Assert.AreSame(mountWatcher, vm.MountWatcher);
    }

    [TestMethod]
    public async Task BrowserSession_DispatchKey_WithoutSurface_DoesNothing()
    {
        var session = new BrowserSession("http://localhost:5000");

        await session.DispatchKeyAsync("e", ctrl: true);

        Assert.IsNull(session.Surface);
    }

    [TestMethod]
    public async Task BrowserSession_DispatchKey_SendsKeydownWithModifiers()
    {
        var (session, browser) = CreateSession();

        await session.DispatchKeyAsync("k", ctrl: true, shift: true);

        var script = browser.Scripts.Single();
        Assert.Contains("key: 'k'", script);
        Assert.Contains("ctrlKey: true", script);
        Assert.Contains("shiftKey: true", script);
    }
}
