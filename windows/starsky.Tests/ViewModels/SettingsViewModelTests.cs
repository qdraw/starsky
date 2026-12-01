using starsky.Tests.FakeCreateAn;
using starsky.Tests.Helpers;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class SettingsViewModelTests
{
    private sealed record Sut(
        SettingsViewModel ViewModel,
        SettingsService Settings,
        FakeRemoteUrlValidator Validator,
        FakeWindowManager Windows,
        FakeUpdateService Updates,
        FakeDialogService Dialogs,
        FakeLanguageService Languages);

    private static Sut Create(Action<DesktopSettings>? configure = null)
    {
        var settings = TestSettings.Create(configure);
        var validator = new FakeRemoteUrlValidator();
        var windows = new FakeWindowManager();
        var updates = new FakeUpdateService();
        var dialogs = new FakeDialogService();
        var languages = new FakeLanguageService();
        var vm = new SettingsViewModel(settings, validator, windows, updates, dialogs, languages);
        return new Sut(vm, settings, validator, windows, updates, dialogs, languages);
    }

    [TestMethod]
    public void Constructor_ReflectsSavedSettings()
    {
        var sut = Create(s =>
        {
            s.Mode = RuntimeMode.Remote;
            s.RemoteBaseUrl = "https://photos.example.com";
            s.UpdateCheckEnabled = false;
            s.UpdatePreRelease = true;
        });

        Assert.IsTrue(sut.ViewModel.IsRemoteMode);
        Assert.IsFalse(sut.ViewModel.IsLocalMode);
        Assert.AreEqual("https://photos.example.com", sut.ViewModel.RemoteUrl);
        Assert.IsFalse(sut.ViewModel.UpdateCheckEnabled);
        Assert.IsTrue(sut.ViewModel.UpdatePreRelease);
    }

    [TestMethod]
    public void Constructor_DoesNotReopenWindows()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);

        Assert.AreEqual(0, sut.Windows.ReopenAllCount);
    }

    [TestMethod]
    public void SelectingRemote_SavesMode_WithoutReopeningWindows()
    {
        var sut = Create();

        sut.ViewModel.IsRemoteMode = true;

        Assert.AreEqual(RuntimeMode.Remote, sut.Settings.Current.Mode);
        Assert.IsFalse(sut.ViewModel.IsLocalMode);
        Assert.AreEqual(0, sut.Windows.ReopenAllCount);
    }

    [TestMethod]
    public void SelectingLocal_AfterRemote_SavesModeAndReopensWindows()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);

        sut.ViewModel.IsLocalMode = true;

        Assert.AreEqual(RuntimeMode.Local, sut.Settings.Current.Mode);
        Assert.AreEqual(1, sut.Windows.ReopenAllCount);
    }

    [TestMethod]
    public void SelectingLocal_WhenAlreadyLocal_DoesNothing()
    {
        var sut = Create();

        sut.ViewModel.IsLocalMode = true;

        Assert.AreEqual(0, sut.Windows.ReopenAllCount);
    }

    [TestMethod]
    public void UncheckingRadio_IsIgnored()
    {
        // WPF writes `false` to the radio that was unchecked.
        var sut = Create();

        sut.ViewModel.IsLocalMode = false;

        Assert.AreEqual(RuntimeMode.Local, sut.Settings.Current.Mode);
        Assert.IsTrue(sut.ViewModel.IsLocalMode);
    }

    [TestMethod]
    public void ModeChange_NotifiesBothRadios_AndSaveUrlAvailability()
    {
        var sut = Create();
        var names = new List<string?>();
        sut.ViewModel.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        var canExecuteChanged = 0;
        sut.ViewModel.SaveUrlCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        Assert.IsFalse(sut.ViewModel.SaveUrlCommand.CanExecute(null));
        sut.ViewModel.IsRemoteMode = true;

        CollectionAssert.IsSubsetOf(
            new[] { nameof(SettingsViewModel.IsLocalMode), nameof(SettingsViewModel.IsRemoteMode) }, names);
        Assert.AreEqual(1, canExecuteChanged);
        Assert.IsTrue(sut.ViewModel.SaveUrlCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task SaveUrl_Valid_TrimsSavesAndReopensWindows()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);
        sut.ViewModel.RemoteUrl = "  https://photos.example.com/  ";

        await sut.ViewModel.SaveUrlCommand.ExecuteAsync();

        Assert.AreSequenceEqual(["https://photos.example.com/"], sut.Validator.Validated);
        Assert.AreEqual("https://photos.example.com", sut.Settings.Current.RemoteBaseUrl);
        Assert.AreEqual(FeedbackKind.Success, sut.ViewModel.FeedbackKind);
        Assert.AreEqual("Setting is saved", sut.ViewModel.FeedbackMessage);
        Assert.AreEqual(1, sut.Windows.ReopenAllCount);
    }

    [TestMethod]
    public async Task SaveUrl_Invalid_ShowsErrorAndDoesNotSave()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);
        sut.Validator.Result = new UrlValidationResult(false, "Invalid URL format");
        sut.ViewModel.RemoteUrl = "nope";

        await sut.ViewModel.SaveUrlCommand.ExecuteAsync();

        Assert.AreEqual(string.Empty, sut.Settings.Current.RemoteBaseUrl);
        Assert.AreEqual(FeedbackKind.Error, sut.ViewModel.FeedbackKind);
        Assert.Contains("Invalid URL format", sut.ViewModel.FeedbackMessage);
        Assert.AreEqual(0, sut.Windows.ReopenAllCount);
    }

    [TestMethod]
    public async Task SaveUrl_InLocalMode_IsNotExecuted()
    {
        var sut = Create();

        await sut.ViewModel.SaveUrlCommand.ExecuteAsync();

        Assert.IsEmpty(sut.Validator.Validated);
    }

    [TestMethod]
    public void UpdateCheckEnabled_Setter_PersistsAndNotifies()
    {
        var sut = Create();
        var names = new List<string?>();
        sut.ViewModel.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        sut.ViewModel.UpdateCheckEnabled = false;

        Assert.IsFalse(sut.Settings.Current.UpdateCheckEnabled);
        Assert.Contains(nameof(SettingsViewModel.UpdateCheckEnabled), names);
    }

    [TestMethod]
    public void UpdatePreRelease_Setter_Persists()
    {
        var sut = Create();

        sut.ViewModel.UpdatePreRelease = true;

        Assert.IsTrue(sut.Settings.Current.UpdatePreRelease);
    }

    [TestMethod]
    public void UpdateSettings_SameValue_DoesNotNotify()
    {
        var sut = Create();
        var raised = 0;
        sut.ViewModel.PropertyChanged += (_, _) => raised++;

        sut.ViewModel.UpdateCheckEnabled = true;
        sut.ViewModel.UpdatePreRelease = false;

        Assert.AreEqual(0, raised);
    }

    [TestMethod]
    public void CanCheckForUpdates_FollowsInstallState()
    {
        var sut = Create();
        Assert.IsFalse(sut.ViewModel.CanCheckForUpdates);

        sut.Updates.IsVelopackAvailable = true;

        Assert.IsTrue(sut.ViewModel.CanCheckForUpdates);
    }

    [TestMethod]
    public async Task CheckNow_UpdateAvailable_OpensUpdateDialog()
    {
        var sut = Create();
        sut.Updates.CheckResult = true;

        await sut.ViewModel.CheckNowCommand.ExecuteAsync();

        Assert.AreEqual(1, sut.Dialogs.UpdateCount);
        Assert.IsEmpty(sut.Dialogs.Messages);
        Assert.AreEqual("Check now", sut.ViewModel.CheckNowText);
    }

    [TestMethod]
    public async Task CheckNow_NoUpdate_ShowsUpToDateMessage()
    {
        var sut = Create();

        await sut.ViewModel.CheckNowCommand.ExecuteAsync();

        Assert.AreEqual(0, sut.Dialogs.UpdateCount);
        Assert.AreEqual("You're up to date.", sut.Dialogs.Messages.Single().Message);
    }

    [TestMethod]
    public async Task CheckNow_WhileChecking_ShowsCheckingText()
    {
        var sut = Create();
        sut.Updates.CheckGate = new TaskCompletionSource<bool>();

        var running = sut.ViewModel.CheckNowCommand.ExecuteAsync();

        Assert.AreEqual("Checking…", sut.ViewModel.CheckNowText);

        sut.Updates.CheckGate.SetResult(false);
        await running;
        Assert.AreEqual("Check now", sut.ViewModel.CheckNowText);
    }

    [TestMethod]
    public async Task SaveUrl_ValidationFailsWithoutMessage_StillShowsError()
    {
        var sut = Create(s => s.Mode = RuntimeMode.Remote);
        sut.Validator.Result = new UrlValidationResult(false, null);

        await sut.ViewModel.SaveUrlCommand.ExecuteAsync();

        Assert.AreEqual(FeedbackKind.Error, sut.ViewModel.FeedbackKind);
    }

    [TestMethod]
    public async Task CheckNow_WhenCheckFails_RestoresButtonText()
    {
        var sut = Create();
        sut.Updates.CheckException = new InvalidOperationException("offline");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => sut.ViewModel.CheckNowCommand.ExecuteAsync());

        Assert.AreEqual("Check now", sut.ViewModel.CheckNowText);
    }

    // ── Language ──────────────────────────────────────────────────────────────

    [TestMethod]
    public void LanguageOptions_StartWithSystemDefaultThenSupportedLanguages()
    {
        var sut = Create();

        Assert.AreSequenceEqual(["", "en", "nl"], sut.ViewModel.LanguageOptions.Select(o => o.Code).ToArray());
        Assert.AreEqual("System default", sut.ViewModel.LanguageOptions[0].DisplayName);
    }

    [TestMethod]
    public void SelectedLanguage_DefaultsToSystem_WhenNothingSaved()
    {
        Assert.AreEqual(string.Empty, Create().ViewModel.SelectedLanguage.Code);
    }

    [TestMethod]
    public void SelectedLanguage_ReflectsSavedLanguage()
    {
        Assert.AreEqual("nl", Create(s => s.Language = "nl").ViewModel.SelectedLanguage.Code);
    }

    [TestMethod]
    public void SelectedLanguage_UnknownSavedCode_FallsBackToSystem()
    {
        Assert.AreEqual(string.Empty, Create(s => s.Language = "xx").ViewModel.SelectedLanguage.Code);
    }

    [TestMethod]
    public void SelectingLanguage_SavesAppliesAndTellsUserToRestart()
    {
        var sut = Create();
        var dutch = sut.ViewModel.LanguageOptions.Single(o => o.Code == "nl");

        sut.ViewModel.SelectedLanguage = dutch;

        Assert.AreEqual("nl", sut.Settings.Current.Language);
        Assert.AreSequenceEqual(["nl"], sut.Languages.Applied);
        Assert.AreSame(dutch, sut.ViewModel.SelectedLanguage);
        Assert.AreEqual("Restart Starsky to apply the new language everywhere.", sut.Dialogs.Messages.Single().Message);
    }

    [TestMethod]
    public void SelectingSystemDefault_ClearsSavedLanguage()
    {
        var sut = Create(s => s.Language = "nl");

        sut.ViewModel.SelectedLanguage = sut.ViewModel.LanguageOptions[0];

        Assert.AreEqual(string.Empty, sut.Settings.Current.Language);
        Assert.AreSequenceEqual([""], sut.Languages.Applied);
    }

    [TestMethod]
    public void SelectingSameLanguage_DoesNothing()
    {
        var sut = Create(s => s.Language = "nl");

        sut.ViewModel.SelectedLanguage = sut.ViewModel.SelectedLanguage;

        Assert.IsEmpty(sut.Languages.Applied);
        Assert.IsEmpty(sut.Dialogs.Messages);
    }

    [TestMethod]
    public void SelectingNothing_IsIgnored()
    {
        // WPF writes null while the item list is being replaced.
        var sut = Create();

        sut.ViewModel.SelectedLanguage = null!;

        Assert.IsEmpty(sut.Languages.Applied);
    }

    [TestMethod]
    public void LanguageChange_Notifies()
    {
        var sut = Create();
        var names = new List<string?>();
        sut.ViewModel.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        sut.ViewModel.SelectedLanguage = sut.ViewModel.LanguageOptions[1];

        Assert.Contains(nameof(SettingsViewModel.SelectedLanguage), names);
    }
}
