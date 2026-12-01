using Starsky.Desktop.Resources;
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

                progress.Report(Strings.Get("Splash.StartingBackend"));
                await backend.StartAsync(port);
                await backend.WaitUntilReadyAsync(port, progress);
            }
            else if (string.IsNullOrWhiteSpace(settings.Current.RemoteBaseUrl))
            {
                return StartupResult.Fail(Strings.Get("Startup.NoRemoteUrl"));
            }

            watcher.Start();
            await mountWatcher.OnStartupAsync();

            progress.Report(Strings.Get("Splash.OpeningWindows"));
            windowManager.RestoreWindows();
            return StartupResult.Ok;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Startup failed");
            return StartupResult.Fail(Strings.Format("Startup.Failed", ex.Message));
        }
    }

    public async Task StopAsync()
    {
        logger.LogInformation("Starsky Desktop shutting down");
        mountWatcher.OnShutdown();
        watcher.Stop();
        windowManager.CloseAll();

        // App.OnExit blocks on this task because the process ends when OnExit returns. Run the
        // backend stop on the thread pool: its continuations must not be posted back to the (blocked)
        // UI thread, which would deadlock.
        await Task.Run(backend.StopAsync).ConfigureAwait(false);
        logger.LogInformation("Shutdown complete");
    }
}
