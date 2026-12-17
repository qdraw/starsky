using Starsky.Desktop.Resources;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

/// <summary>State and toggle command of the Settings → Mount Watcher submenu.</summary>
public sealed class MountWatcherMenuViewModel : ObservableObject
{
    private readonly IMountWatcherLifecycle _lifecycle;
    private readonly IDialogService _dialogs;
    private string _statusText = string.Empty;
    private bool _isStatusVisible;
    private string _toggleHeader = string.Empty;

    public MountWatcherMenuViewModel(IMountWatcherLifecycle lifecycle, IDialogService dialogs)
    {
        _lifecycle = lifecycle;
        _dialogs = dialogs;
        ToggleCommand = new AsyncRelayCommand(ToggleAsync);
        Refresh();
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool IsStatusVisible
    {
        get => _isStatusVisible;
        private set => SetProperty(ref _isStatusVisible, value);
    }

    public string ToggleHeader
    {
        get => _toggleHeader;
        private set => SetProperty(ref _toggleHeader, value);
    }

    public AsyncRelayCommand ToggleCommand { get; }

    private static bool IsInstalled(MountWatcherStatus status) =>
        status is MountWatcherStatus.Running or MountWatcherStatus.Stopped;

    /// <summary>Re-reads the service state; call when the submenu opens.</summary>
    public void Refresh()
    {
        var status = _lifecycle.GetStatus();
        if (IsInstalled(status))
        {
            StatusText = Strings.Format("MountWatcher.Status", Strings.Get($"MountWatcher.Status.{status}"));
            IsStatusVisible = true;
            ToggleHeader = Strings.Get("MountWatcher.Disable");
        }
        else
        {
            IsStatusVisible = false;
            ToggleHeader = Strings.Get("MountWatcher.Enable");
        }
    }

    private async Task ToggleAsync()
    {
        var disabling = IsInstalled(_lifecycle.GetStatus());
        var ok = await _lifecycle.SetEnabledAsync(!disabling);
        if (!ok)
        {
            var message = disabling
                ? Strings.Get("MountWatcher.DisableFailed")
                : Strings.Get("MountWatcher.EnableFailed");
            _dialogs.ShowMessage(Strings.Get("MountWatcher.Title"), message, MessageKind.Warning);
        }

        Refresh();
    }
}
