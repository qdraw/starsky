namespace Starsky.Desktop.Services;

public interface IMountWatcherLifecycle
{
    Task OnStartupAsync();
    void OnShutdown();
    MountWatcherStatus GetStatus();

    /// <summary>Enables or disables the service and, when that succeeded, remembers the choice.</summary>
    Task<bool> SetEnabledAsync(bool enabled);
}
