using Microsoft.Extensions.Logging;
using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

/// <summary>
/// Orders application startup and shutdown so <c>App</c> only has to show progress and errors.
/// </summary>
public class ApplicationLifecycle(
    ISettingsService settings,
    IBackendService backend,
    IFileWatcherService watcher,
    IMountWatcherLifecycle mountWatcher,
    IWindowManager windowManager,
    ILogger<ApplicationLifecycle> logger) : IApplicationLifecycle
{
    public async Task<StartupResult> StartAsync(IProgress<string> progress)
    {
        try
        {
            if (settings.Current.Mode == RuntimeMode.Local)
            {
                var port = PortFinder.FindFreePort();
                windowManager.SetLocalPort(port);
                logger.LogInformation("Using port {Port}", port);

                progress.Report("Starting backend…");
                await backend.StartAsync(port);
                await backend.WaitUntilReadyAsync(port, progress);
            }
            else if (string.IsNullOrWhiteSpace(settings.Current.RemoteBaseUrl))
            {
                return StartupResult.Fail(
                    "No remote server URL configured.\nOpen Settings → Connection Settings to set one.");
            }

            watcher.Start();
            await mountWatcher.OnStartupAsync();

            progress.Report("Opening Starsky…");
            windowManager.RestoreWindows();
            return StartupResult.Ok;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Startup failed");
            return StartupResult.Fail($"Startup failed:\n{ex.Message}");
        }
    }

    public async Task StopAsync()
    {
        logger.LogInformation("Starsky Desktop shutting down");
        mountWatcher.OnShutdown();
        watcher.Stop();
        windowManager.CloseAll();
        await backend.StopAsync();
        logger.LogInformation("Shutdown complete");
    }
}
