namespace Starsky.Desktop.Services;

public interface IUpdateService
{
    bool IsVelopackAvailable { get; }
    string? PendingGitHubReleaseUrl { get; }
    bool IsGitHubFallbackUpdate { get; }
    Task<bool> CheckAsync();
    Task<bool> CheckNowAsync();
    Task ApplyUpdateAsync();
    void RecordWarningShown();
}
