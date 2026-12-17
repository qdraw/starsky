using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

/// <summary>What <see cref="WindowManager"/> needs from a main window, without depending on WPF.</summary>
public interface IMainWindow
{
    event EventHandler? Closing;
    event EventHandler? Closed;

    SavedWindowState GetCurrentState();
    void Reload();
    void Show();
    void Close();
}
