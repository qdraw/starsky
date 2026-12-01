using Starsky.Desktop.Resources;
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
            return FileEditResult.Fail(Strings.Get("Error.NoFile"));
        }

        var filePath = System.Web.HttpUtility.ParseQueryString(uri.Query)["f"];
        if (string.IsNullOrEmpty(filePath))
        {
            return FileEditResult.Fail(Strings.Get("Error.NoFileParameter"));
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
            return FileEditResult.Fail(Strings.Format("Error.OpenFile", ex.Message));
        }
    }
}
