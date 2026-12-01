namespace Starsky.Desktop.Services;

public interface IFileDownloadService
{
    Task DownloadAndOpenAsync(string starskyPath, string baseUrl, bool openFile = true, string? cookieHeader = null);
}
