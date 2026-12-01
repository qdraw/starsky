using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

public interface IWindowManager
{
    bool IsTerminating { get; }
    void SetLocalPort(int port);
    void OpenMainWindow(string? route, SavedWindowState? geometry);
    void RestoreWindows();
    void PersistCurrentState();
    void CloseAll(bool saveState = true);
    void ReopenAll();
    void ReloadAll();
}
