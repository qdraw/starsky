using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeUpdateService : IUpdateService
{
    public bool IsVelopackAvailable { get; set; }
    public string? PendingGitHubReleaseUrl { get; set; }
    public bool IsGitHubFallbackUpdate { get; set; }
    public bool CheckResult;
    public Exception? CheckException;
    public Exception? ApplyException;
    public int CheckCount;
    public int ApplyCount;
    public int WarningShownCount;

    public Task<bool> CheckAsync()
    {
        CheckCount++;
        return CheckException != null ? Task.FromException<bool>(CheckException) : Task.FromResult(CheckResult);
    }

    public Task<bool> CheckNowAsync() => CheckAsync();

    public Task ApplyUpdateAsync()
    {
        ApplyCount++;
        return ApplyException != null ? Task.FromException(ApplyException) : Task.CompletedTask;
    }

    public void RecordWarningShown() => WarningShownCount++;
}
