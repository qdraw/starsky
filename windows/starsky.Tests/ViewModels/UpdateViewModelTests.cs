using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class UpdateViewModelTests
{
    private sealed record Sut(
        UpdateViewModel ViewModel,
        FakeUpdateService Updates,
        FakeExternalLauncher Launcher,
        FakeDialogService Dialogs,
        List<string> CloseRequests);

    private static Sut Create(bool githubFallback = false)
    {
        var updates = new FakeUpdateService
        {
            IsGitHubFallbackUpdate = githubFallback,
            PendingGitHubReleaseUrl = githubFallback ? "https://example.test/releases/1.0" : null
        };
        var launcher = new FakeExternalLauncher();
        var dialogs = new FakeDialogService();
        var vm = new UpdateViewModel(updates, launcher, dialogs);
        var closes = new List<string>();
        vm.CloseRequested += (_, _) => closes.Add("close");
        return new Sut(vm, updates, launcher, dialogs, closes);
    }

    [TestMethod]
    public void InstallableUpdate_ShowsUpdateNowText()
    {
        var sut = Create();

        Assert.AreEqual("Update Now", sut.ViewModel.ActionButtonText);
        Assert.Contains("Update Now", sut.ViewModel.Description);
    }

    [TestMethod]
    public void GitHubFallback_ShowsGoToReleaseText()
    {
        var sut = Create(githubFallback: true);

        Assert.AreEqual("Go to Release", sut.ViewModel.ActionButtonText);
        Assert.Contains("Go to Release", sut.ViewModel.Description);
    }

    [TestMethod]
    public async Task Action_GitHubFallback_OpensReleaseRecordsWarningAndCloses()
    {
        var sut = Create(githubFallback: true);

        await sut.ViewModel.ActionCommand.ExecuteAsync();

        Assert.AreSequenceEqual(["https://example.test/releases/1.0"], sut.Launcher.Opened);
        Assert.AreEqual(1, sut.Updates.WarningShownCount);
        Assert.HasCount(1, sut.CloseRequests);
        Assert.AreEqual(0, sut.Updates.ApplyCount);
    }

    [TestMethod]
    public async Task Action_Installable_AppliesUpdateAndStaysBusy()
    {
        var sut = Create();

        await sut.ViewModel.ActionCommand.ExecuteAsync();

        Assert.AreEqual(1, sut.Updates.ApplyCount);
        // The app restarts on success, so the window stays disabled.
        Assert.IsTrue(sut.ViewModel.IsBusy);
        Assert.IsFalse(sut.ViewModel.IsIdle);
        Assert.IsEmpty(sut.CloseRequests);
    }

    [TestMethod]
    public async Task Action_WhenApplyFails_ReportsErrorAndReenables()
    {
        var sut = Create();
        sut.Updates.ApplyException = new InvalidOperationException("disk full");

        await sut.ViewModel.ActionCommand.ExecuteAsync();

        Assert.IsFalse(sut.ViewModel.IsBusy);
        Assert.IsTrue(sut.ViewModel.IsIdle);
        var message = sut.Dialogs.Messages.Single();
        Assert.AreEqual("Update Error", message.Title);
        Assert.AreEqual("Update failed: disk full", message.Message);
        Assert.AreEqual(MessageKind.Error, message.Kind);
    }

    [TestMethod]
    public void Close_RecordsWarningAndRequestsClose()
    {
        var sut = Create();

        sut.ViewModel.CloseCommand.Execute(null);

        Assert.AreEqual(1, sut.Updates.WarningShownCount);
        Assert.HasCount(1, sut.CloseRequests);
    }

    [TestMethod]
    public void IsBusy_Change_NotifiesIsIdle()
    {
        var sut = Create();
        var names = new List<string?>();
        sut.ViewModel.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        _ = sut.ViewModel.ActionCommand.ExecuteAsync();

        Assert.Contains(nameof(UpdateViewModel.IsIdle), names);
    }
}
