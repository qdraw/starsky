using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeMountWatcherLifecycle : IMountWatcherLifecycle
{
    public MountWatcherStatus Status { get; set; } = MountWatcherStatus.NotInstalled;
    public bool SetEnabledResult = true;
    public List<bool> SetEnabledCalls { get; } = [];
    public int StartupCount;
    public int ShutdownCount;

    public Task OnStartupAsync()
    {
        StartupCount++;
        return Task.CompletedTask;
    }

    public void OnShutdown() => ShutdownCount++;
    public MountWatcherStatus GetStatus() => Status;

    public Task<bool> SetEnabledAsync(bool enabled)
    {
        SetEnabledCalls.Add(enabled);
        return Task.FromResult(SetEnabledResult);
    }
}
