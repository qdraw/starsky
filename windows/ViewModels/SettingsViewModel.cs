using Starsky.Desktop.Resources;
using Starsky.Desktop.Models;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

public enum FeedbackKind { None, Info, Success, Error }

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settings;
    private readonly IRemoteUrlValidator _validator;
    private readonly IWindowManager _windowManager;
    private readonly IUpdateService _updateService;
    private readonly IDialogService _dialogs;

    private RuntimeMode _mode;
    private string _remoteUrl;
    private string _feedbackMessage = string.Empty;
    private FeedbackKind _feedbackKind;
    private bool _isCheckingForUpdates;
    private readonly ILanguageService _languages;
    private LanguageOption _selectedLanguage;

    public SettingsViewModel(
        ISettingsService settings,
        IRemoteUrlValidator validator,
        IWindowManager windowManager,
        IUpdateService updateService,
        IDialogService dialogs,
        ILanguageService languages)
    {
        _settings = settings;
        _validator = validator;
        _windowManager = windowManager;
        _updateService = updateService;
        _dialogs = dialogs;
        _languages = languages;

        _mode = settings.Current.Mode;
        _remoteUrl = settings.Current.RemoteBaseUrl;

        // An empty code means "follow Windows"; the supported languages come from the service.
        LanguageOptions = [new LanguageOption(string.Empty, Strings.Get("Settings.LanguageSystem")), .. languages.Supported];
        _selectedLanguage = LanguageOptions.FirstOrDefault(o =>
                                string.Equals(o.Code, settings.Current.Language, StringComparison.OrdinalIgnoreCase))
                            ?? LanguageOptions[0];

        SaveUrlCommand = new AsyncRelayCommand(SaveUrlAsync, () => IsRemoteMode);
        CheckNowCommand = new AsyncRelayCommand(CheckNowAsync);
    }

    // Radio buttons bind to both; WPF also writes `false` to the one that was unchecked,
    // which is ignored because the other setter already moved the mode.
    public bool IsLocalMode
    {
        get => _mode == RuntimeMode.Local;
        set
        {
            if (value)
            {
                SelectMode(RuntimeMode.Local);
            }
        }
    }

    public bool IsRemoteMode
    {
        get => _mode == RuntimeMode.Remote;
        set
        {
            if (value)
            {
                SelectMode(RuntimeMode.Remote);
            }
        }
    }

    public string RemoteUrl
    {
        get => _remoteUrl;
        set => SetProperty(ref _remoteUrl, value);
    }

    public string FeedbackMessage
    {
        get => _feedbackMessage;
        private set => SetProperty(ref _feedbackMessage, value);
    }

    public FeedbackKind FeedbackKind
    {
        get => _feedbackKind;
        private set => SetProperty(ref _feedbackKind, value);
    }

    public bool UpdateCheckEnabled
    {
        get => _settings.Current.UpdateCheckEnabled;
        set
        {
            if (_settings.Current.UpdateCheckEnabled == value)
            {
                return;
            }

            _settings.Current.UpdateCheckEnabled = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public bool UpdatePreRelease
    {
        get => _settings.Current.UpdatePreRelease;
        set
        {
            if (_settings.Current.UpdatePreRelease == value)
            {
                return;
            }

            _settings.Current.UpdatePreRelease = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<LanguageOption> LanguageOptions { get; }

    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value == null || value == _selectedLanguage)
            {
                return;
            }

            _selectedLanguage = value;
            _settings.Current.Language = value.Code;
            _settings.Save();
            _languages.Apply(value.Code);
            OnPropertyChanged();

            // Windows already on screen keep the language they were built with.
            // Deferred so the modal box does not run inside the ComboBox's binding update.
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            void Notify() => _dialogs.ShowMessage(Strings.Get("Settings.LanguageTitle"), Strings.Get("Settings.LanguageRestart"));
            if (dispatcher != null)
            {
                dispatcher.BeginInvoke(Notify);
            }
            else
            {
                Notify();
            }
        }
    }

    public bool CanCheckForUpdates =>_updateService.IsVelopackAvailable;

    public string CheckNowText => _isCheckingForUpdates ? Strings.Get("Settings.Checking") : Strings.Get("Settings.CheckNow");

    public AsyncRelayCommand SaveUrlCommand { get; }
    public AsyncRelayCommand CheckNowCommand { get; }

    private void SelectMode(RuntimeMode mode)
    {
        if (_mode == mode)
        {
            return;
        }

        var wasRemote = _mode == RuntimeMode.Remote;
        _mode = mode;
        _settings.Current.Mode = mode;
        _settings.Save();

        OnPropertyChanged(nameof(IsLocalMode));
        OnPropertyChanged(nameof(IsRemoteMode));
        SaveUrlCommand.RaiseCanExecuteChanged();

        // Switching away from a remote server needs the local backend; reopen to pick it up.
        if (mode == RuntimeMode.Local && wasRemote)
        {
            _windowManager.ReopenAll();
        }
    }

    private async Task SaveUrlAsync()
    {
        SetFeedback(FeedbackKind.Info, Strings.Get("Settings.Validating"));

        var url = RemoteUrl.Trim();
        var result = await _validator.ValidateAsync(url);

        if (result.Success)
        {
            _settings.Current.RemoteBaseUrl = url.TrimEnd('/');
            _settings.Save();
            SetFeedback(FeedbackKind.Success, Strings.Get("Settings.Saved"));
            _windowManager.ReopenAll();
        }
        else
        {
            SetFeedback(FeedbackKind.Error, Strings.Format("Settings.ValidationFailed", result.Error ?? string.Empty));
        }
    }

    private async Task CheckNowAsync()
    {
        _isCheckingForUpdates = true;
        OnPropertyChanged(nameof(CheckNowText));

        bool hasUpdate;
        try
        {
            hasUpdate = await _updateService.CheckNowAsync();
        }
        finally
        {
            _isCheckingForUpdates = false;
            OnPropertyChanged(nameof(CheckNowText));
        }

        if (hasUpdate)
        {
            _dialogs.ShowUpdate();
        }
        else
        {
            _dialogs.ShowMessage(Strings.Get("Settings.UpToDateTitle"), Strings.Get("Settings.UpToDate"));
        }
    }

    private void SetFeedback(FeedbackKind kind, string message)
    {
        FeedbackKind = kind;
        FeedbackMessage = message;
    }
}
