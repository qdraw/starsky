using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeBackendService : IBackendService
{
    public int? StartedPort;
    public int? ReadyPort;
    public int StopCount;
    public Exception? StartException;
    public Exception? ReadyException;

    public Task StartAsync(int port)
    {
        StartedPort = port;
        return StartException != null ? Task.FromException(StartException) : Task.CompletedTask;
    }

    public Task WaitUntilReadyAsync(int port, IProgress<string>? progress = null)
    {
        ReadyPort = port;
        return ReadyException != null ? Task.FromException(ReadyException) : Task.CompletedTask;
    }

    public bool YieldOnStop;

    public async Task StopAsync()
    {
        StopCount++;
        if (YieldOnStop)
        {
            await Task.Yield();
        }
    }
}
