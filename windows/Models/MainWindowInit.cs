namespace Starsky.Desktop.Models;

/// <summary>The per-window values for a new main window; services come from the container.</summary>
public sealed record MainWindowInit(string BaseUrl, string InitialRoute, SavedWindowState Geometry);
