using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

public sealed class SettingsMenuViewModel : ObservableObject
{
    public SettingsMenuViewModel(BrowserSession session, IDialogService dialogs, MountWatcherMenuViewModel mountWatcher)
    {
        MountWatcher = mountWatcher;
        ConnectionSettingsCommand = new RelayCommand(dialogs.ShowSettings);
        AppSettingsCommand = new AsyncRelayCommand(() => session.DispatchKeyAsync("k", ctrl: true, shift: true));
    }

    public MountWatcherMenuViewModel MountWatcher { get; }
    public RelayCommand ConnectionSettingsCommand { get; }

    /// <summary>Opens the web app's own settings by forwarding Ctrl+Shift+K.</summary>
    public AsyncRelayCommand AppSettingsCommand { get; }
}
