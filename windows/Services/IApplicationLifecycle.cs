namespace Starsky.Desktop.Services;

public interface IApplicationLifecycle
{
    Task<StartupResult> StartAsync(IProgress<string> progress);
    Task StopAsync();
}

public sealed record StartupResult(bool Success, string? Error = null)
{
    public static StartupResult Ok { get; } = new(true);
    public static StartupResult Fail(string error) => new(false, error);
}
