using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeWindowManager : IWindowManager
{
    public bool IsTerminating { get; set; }
    public int? LocalPort;
    public List<(string? Route, SavedWindowState? Geometry)> Opened { get; } = [];
    public int RestoreCount;
    public int PersistCount;
    public int CloseAllCount;
    public int ReopenAllCount;
    public int ReloadAllCount;

    public void SetLocalPort(int port) => LocalPort = port;
    public void OpenMainWindow(string? route, SavedWindowState? geometry) => Opened.Add((route, geometry));
    public void RestoreWindows() => RestoreCount++;
    public void PersistCurrentState() => PersistCount++;
    public void CloseAll(bool saveState = true) => CloseAllCount++;
    public void ReopenAll() => ReopenAllCount++;
    public void ReloadAll() => ReloadAllCount++;
}
