using System.Net.Http;
using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class FileEditServiceTests
{
    private const string BaseUrl = "https://photos.example.com";

    private static (FileEditService Service, FakeFileDownloadService Download, FakeFileWatcherService Watcher) Create()
    {
        var download = new FakeFileDownloadService();
        var watcher = new FakeFileWatcherService();
        return (new FileEditService(download, watcher, NullLogger<FileEditService>.Instance), download, watcher);
    }

    [TestMethod]
    public async Task OpenAsync_InvalidUrl_Fails()
    {
        var (service, download, _) = Create();

        var result = await service.OpenAsync("not a url", BaseUrl, null);

        Assert.IsFalse(result.Success);
        Assert.IsNull(download.LastCall);
    }

    [TestMethod]
    public async Task OpenAsync_WithoutFileParameter_Fails()
    {
        var (service, download, _) = Create();

        var result = await service.OpenAsync(BaseUrl + "/?t=1", BaseUrl, null);

        Assert.IsFalse(result.Success);
        Assert.AreEqual("No file selected (no 'f' parameter in URL).", result.Error);
        Assert.IsNull(download.LastCall);
    }

    [TestMethod]
    public async Task OpenAsync_DownloadsFileAndRegistersUploadContext()
    {
        var (service, download, watcher) = Create();

        var result = await service.OpenAsync(BaseUrl + "/starsky/?f=%2F2024%2Fa.jpg&t=1", BaseUrl, "a=b");

        Assert.IsTrue(result.Success);
        Assert.AreEqual(("/2024/a.jpg", BaseUrl, (string?)"a=b"), download.LastCall);
        Assert.AreEqual((BaseUrl, (string?)"a=b"), watcher.UploadContext);
    }

    [TestMethod]
    public async Task OpenAsync_DownloadFails_ReturnsFailureWithMessage()
    {
        var (service, download, _) = Create();
        download.Exception = new HttpRequestException("404");

        var result = await service.OpenAsync(BaseUrl + "/?f=/a.jpg", BaseUrl, null);

        Assert.IsFalse(result.Success);
        Assert.AreEqual("Failed to open file:\n404", result.Error);
    }
}
