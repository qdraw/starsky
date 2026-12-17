using Starsky.Desktop.ViewModels;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeBrowserSurface : IBrowserSurface
{
    public string? CurrentUrl { get; set; }
    public double ZoomFactor { get; set; } = 1.0;
    public string? CookieHeader;
    public Exception? CookieException;
    public List<string> Navigated { get; } = [];
    public List<string> Scripts { get; } = [];
    public int ReloadCount;
    public int DevToolsCount;

    public void Navigate(string url) => Navigated.Add(url);
    public void Reload() => ReloadCount++;
    public void OpenDevTools() => DevToolsCount++;

    public Task ExecuteScriptAsync(string script)
    {
        Scripts.Add(script);
        return Task.CompletedTask;
    }

    public Task<string?> GetCookieHeaderAsync(string url) =>
        CookieException != null ? Task.FromException<string?>(CookieException) : Task.FromResult(CookieHeader);
}
