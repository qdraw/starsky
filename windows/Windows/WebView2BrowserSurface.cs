using System.Diagnostics.CodeAnalysis;
using Microsoft.Web.WebView2.Wpf;
using Starsky.Desktop.ViewModels;

namespace Starsky.Desktop.Windows;

/// <summary>Adapts the WebView2 control to the <see cref="IBrowserSurface"/> a view model drives.</summary>
[ExcludeFromCodeCoverage]
internal sealed class WebView2BrowserSurface(WebView2 view) : IBrowserSurface
{
    public string? CurrentUrl => view.CoreWebView2?.Source;

    public double ZoomFactor
    {
        get => view.ZoomFactor;
        set => view.ZoomFactor = value;
    }

    public void Navigate(string url) => view.CoreWebView2?.Navigate(url);

    public void Reload() => view.CoreWebView2?.Reload();

    public void OpenDevTools() => view.CoreWebView2?.OpenDevToolsWindow();

    public async Task ExecuteScriptAsync(string script)
    {
        if (view.CoreWebView2 != null)
        {
            await view.CoreWebView2.ExecuteScriptAsync(script);
        }
    }

    public async Task<string?> GetCookieHeaderAsync(string url)
    {
        if (view.CoreWebView2 == null)
        {
            return null;
        }

        var cookies = await view.CoreWebView2.CookieManager.GetCookiesAsync(url);
        return cookies is { Count: > 0 }
            ? string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"))
            : null;
    }
}
