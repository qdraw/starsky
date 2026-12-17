namespace Starsky.Desktop.Services;

public interface IFileWatcherService
{
    void SetUploadContext(string baseUrl, string? cookieHeader);
    void Start();
    void Stop();
}
