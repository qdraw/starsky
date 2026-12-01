using Microsoft.Extensions.Logging;

namespace Starsky.Desktop.Services;

public class FileEditService(
    IFileDownloadService fileDownload,
    IFileWatcherService watcher,
    ILogger<FileEditService> logger) : IFileEditService
{
    public async Task<FileEditResult> OpenAsync(string currentUrl, string baseUrl, string? cookieHeader)
    {
        if (!Uri.TryCreate(currentUrl, UriKind.Absolute, out var uri))
        {
            return FileEditResult.Fail("No file selected.");
        }

        var filePath = System.Web.HttpUtility.ParseQueryString(uri.Query)["f"];
        if (string.IsNullOrEmpty(filePath))
        {
            return FileEditResult.Fail("No file selected (no 'f' parameter in URL).");
        }

        try
        {
            watcher.SetUploadContext(baseUrl, cookieHeader);
            await fileDownload.DownloadAndOpenAsync(filePath, baseUrl, cookieHeader: cookieHeader);
            return FileEditResult.Ok;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "EditFile failed");
            return FileEditResult.Fail($"Failed to open file:\n{ex.Message}");
        }
    }
}
