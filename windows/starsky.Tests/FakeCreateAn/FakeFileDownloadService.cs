using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeFileDownloadService : IFileDownloadService
{
    public Exception? Exception;
    public (string Path, string BaseUrl, string? Cookie)? LastCall;

    public Task DownloadAndOpenAsync(string starskyPath, string baseUrl, bool openFile = true, string? cookieHeader = null)
    {
        LastCall = (starskyPath, baseUrl, cookieHeader);
        return Exception != null ? Task.FromException(Exception) : Task.CompletedTask;
    }
}
