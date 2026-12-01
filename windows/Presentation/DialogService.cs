using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;
using Starsky.Desktop.Windows;

namespace Starsky.Desktop.Presentation;

/// <summary>
/// Opens the app's windows and message boxes. All calls are marshalled to the UI thread so
/// callers (for example the background update check) need not care which thread they run on.
/// </summary>
[ExcludeFromCodeCoverage]
public class DialogService(Func<SettingsWindow> createSettingsWindow, Func<UpdateWindow> createUpdateWindow) : IDialogService
{
    public void ShowError(string message) => OnUiThread(() =>
        new ErrorWindow(new ErrorViewModel(message)).ShowDialog());

    public void ShowMessage(string title, string message, MessageKind kind = MessageKind.Information) =>
        OnUiThread(() => MessageBox.Show(message, title, MessageBoxButton.OK, kind switch
        {
            MessageKind.Warning => MessageBoxImage.Warning,
            MessageKind.Error => MessageBoxImage.Error,
            _ => MessageBoxImage.Information
        }));

    public void ShowAbout() => OnUiThread(() =>
        new AboutWindow(new AboutViewModel(ApplicationInfo.Version)) { Owner = ActiveWindow() }.ShowDialog());

    public void ShowSettings() => OnUiThread(() =>
    {
        var window = createSettingsWindow();
        window.Owner = ActiveWindow();
        window.Show();
    });

    private UpdateWindow? _updateWindow;

    public void ShowUpdate() => OnUiThread(() =>
    {
        if (_updateWindow == null)
        {
            _updateWindow = createUpdateWindow();
            _updateWindow.Closed += (_, _) => _updateWindow = null;
            _updateWindow.Show();
        }

        _updateWindow.Activate();
    });

    private static Window? ActiveWindow() =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);

    private static void OnUiThread(Action action)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.Invoke(action);
        }
    }
}
