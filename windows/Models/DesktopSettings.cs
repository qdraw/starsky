namespace Starsky.Desktop.Models;

public class DesktopSettings
{
    public RuntimeMode Mode { get; set; } = RuntimeMode.Local;
    public string RemoteBaseUrl { get; set; } = string.Empty;
    public bool UpdateCheckEnabled { get; set; } = true;
    public bool UpdatePreRelease { get; set; } = false;
    public DateTime? LastUpdateWarningShown { get; set; }
    public List<SavedWindowState> Windows { get; set; } = [];
    public bool MountWatcherEnabled { get; set; } = false;

    /// <summary>UI language code ("en", "nl"); empty follows the Windows display language.</summary>
    public string Language { get; set; } = string.Empty;
}
