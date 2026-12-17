using Microsoft.Extensions.Logging;

namespace Starsky.Desktop.Services;

/// <summary>Checks for an update shortly after startup and tells the user when one exists.</summary>
public class UpdateCheckScheduler(
    IUpdateService updateService,
    IDialogService dialogs,
    ILogger<UpdateCheckScheduler> logger)
{
    /// <summary>Fire-and-forget; failures are logged, never thrown.</summary>
    public void ScheduleStartupCheck(TimeSpan delay) => _ = RunAsync(delay);

    internal async Task RunAsync(TimeSpan delay)
    {
        try
        {
            // The delay keeps the check from competing with startup work.
            await Task.Delay(delay).ConfigureAwait(false);
            if (await updateService.CheckAsync().ConfigureAwait(false))
            {
                dialogs.ShowUpdate();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[UpdateCheckScheduler] Update check or update dialog failed");
        }
    }
}
