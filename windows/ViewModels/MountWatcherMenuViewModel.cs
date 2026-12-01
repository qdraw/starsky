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

    private bool IsInstalled(MountWatcherStatus status) =>
        status is MountWatcherStatus.Running or MountWatcherStatus.Stopped;

    /// <summary>Re-reads the service state; call when the submenu opens.</summary>
    public void Refresh()
    {
        var status = _lifecycle.GetStatus();
        if (IsInstalled(status))
        {
            StatusText = $"Status: {status}";
            IsStatusVisible = true;
            ToggleHeader = "Disable _Mount Watcher";
        }
        else
        {
            IsStatusVisible = false;
            ToggleHeader = "Enable _Mount Watcher (requires admin)";
        }
    }

    private async Task ToggleAsync()
    {
        var disabling = IsInstalled(_lifecycle.GetStatus());
        var ok = await _lifecycle.SetEnabledAsync(!disabling);
        if (!ok)
        {
            var message = disabling
                ? "Failed to disable Mount Watcher."
                : "Failed to enable Mount Watcher.\n\nEnsure the starskymountwatchercli.exe binary is present and that you approved the administrator prompt.";
            _dialogs.ShowMessage("Mount Watcher", message, MessageKind.Warning);
        }

        Refresh();
    }
}
