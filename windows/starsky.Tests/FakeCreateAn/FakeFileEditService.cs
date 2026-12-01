using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeFileEditService : IFileEditService
{
    public FileEditResult Result { get; set; } = FileEditResult.Ok;
    public (string CurrentUrl, string BaseUrl, string? Cookie)? LastCall;

    public Task<FileEditResult> OpenAsync(string currentUrl, string baseUrl, string? cookieHeader)
    {
        LastCall = (currentUrl, baseUrl, cookieHeader);
        return Task.FromResult(Result);
    }
}
