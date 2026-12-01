using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class MountWatcherMenuViewModelTests
{
    private static (MountWatcherMenuViewModel Vm, FakeMountWatcherLifecycle Lifecycle, FakeDialogService Dialogs)
        Create(MountWatcherStatus status)
    {
        var lifecycle = new FakeMountWatcherLifecycle { Status = status };
        var dialogs = new FakeDialogService();
        return (new MountWatcherMenuViewModel(lifecycle, dialogs), lifecycle, dialogs);
    }

    [TestMethod]
    [DataRow(MountWatcherStatus.Running)]
    [DataRow(MountWatcherStatus.Stopped)]
    public void Installed_ShowsStatusAndDisableHeader(MountWatcherStatus status)
    {
        var (vm, _, _) = Create(status);

        Assert.IsTrue(vm.IsStatusVisible);
        Assert.AreEqual($"Status: {status}", vm.StatusText);
        Assert.AreEqual("Disable _Mount Watcher", vm.ToggleHeader);
    }

    [TestMethod]
    [DataRow(MountWatcherStatus.NotInstalled)]
    [DataRow(MountWatcherStatus.Unknown)]
    public void NotInstalled_HidesStatusAndOffersEnable(MountWatcherStatus status)
    {
        var (vm, _, _) = Create(status);

        Assert.IsFalse(vm.IsStatusVisible);
        Assert.AreEqual("Enable _Mount Watcher (requires admin)", vm.ToggleHeader);
    }

    [TestMethod]
    public void Refresh_PicksUpStatusChange()
    {
        var (vm, lifecycle, _) = Create(MountWatcherStatus.NotInstalled);

        lifecycle.Status = MountWatcherStatus.Running;
        vm.Refresh();

        Assert.IsTrue(vm.IsStatusVisible);
        Assert.AreEqual("Status: Running", vm.StatusText);
    }

    [TestMethod]
    public async Task Toggle_WhenInstalled_Disables()
    {
        var (vm, lifecycle, dialogs) = Create(MountWatcherStatus.Running);

        await vm.ToggleCommand.ExecuteAsync();

        Assert.AreSequenceEqual([false], lifecycle.SetEnabledCalls);
        Assert.IsEmpty(dialogs.Messages);
    }

    [TestMethod]
    public async Task Toggle_WhenNotInstalled_Enables()
    {
        var (vm, lifecycle, _) = Create(MountWatcherStatus.NotInstalled);

        await vm.ToggleCommand.ExecuteAsync();

        Assert.AreSequenceEqual([true], lifecycle.SetEnabledCalls);
    }

    [TestMethod]
    public async Task Toggle_DisableFails_ShowsWarning()
    {
        var (vm, lifecycle, dialogs) = Create(MountWatcherStatus.Running);
        lifecycle.SetEnabledResult = false;

        await vm.ToggleCommand.ExecuteAsync();

        var message = dialogs.Messages.Single();
        Assert.AreEqual("Failed to disable Mount Watcher.", message.Message);
        Assert.AreEqual(MessageKind.Warning, message.Kind);
    }

    [TestMethod]
    public async Task Toggle_EnableFails_ExplainsWhatToCheck()
    {
        var (vm, lifecycle, dialogs) = Create(MountWatcherStatus.NotInstalled);
        lifecycle.SetEnabledResult = false;

        await vm.ToggleCommand.ExecuteAsync();

        Assert.Contains("starskymountwatchercli.exe", dialogs.Messages.Single().Message);
        Assert.AreEqual(MessageKind.Warning, dialogs.Messages.Single().Kind);
    }
}
