namespace Starsky.Desktop.Services;

public interface IBackendService
{
    Task StartAsync(int port);

    /// <summary>Waits for the backend health endpoint and verifies the backend accepts this app version.</summary>
    Task WaitUntilReadyAsync(int port, IProgress<string>? progress = null);

    Task StopAsync();
}
