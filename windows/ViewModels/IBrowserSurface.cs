namespace Starsky.Desktop.ViewModels;

/// <summary>
/// The slice of the embedded browser a view model may drive. Implemented by the view so the
/// view model never references WebView2.
/// </summary>
public interface IBrowserSurface
{
    string? CurrentUrl { get; }
    double ZoomFactor { get; set; }
    void Navigate(string url);
    void Reload();
    void OpenDevTools();
    Task ExecuteScriptAsync(string script);
    Task<string?> GetCookieHeaderAsync(string url);
}
