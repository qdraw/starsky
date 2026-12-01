using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeFileWatcherService : IFileWatcherService
{
    public int StartCount;
    public int StopCount;
    public (string BaseUrl, string? Cookie)? UploadContext;

    public void SetUploadContext(string baseUrl, string? cookieHeader) => UploadContext = (baseUrl, cookieHeader);
    public void Start() => StartCount++;
    public void Stop() => StopCount++;
}
