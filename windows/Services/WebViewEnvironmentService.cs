using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Web.WebView2.Core;

namespace Starsky.Desktop.Services;

[ExcludeFromCodeCoverage]
public class WebViewEnvironmentService : IWebViewEnvironmentService
{
    private CoreWebView2Environment? _environment;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<CoreWebView2Environment> GetEnvironmentAsync()
    {
        if (_environment != null)
        {
	        return _environment;
        }

        await _lock.WaitAsync();
        try
        {
            _environment ??= await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: ApplicationPaths.WebView2UserData,
                options: new CoreWebView2EnvironmentOptions
                {
                    // Page language (Accept-Language, navigator.language) and browser UI follow the app.
                    // WebView2 fixes this per process, so a changed language applies after a restart.
                    Language = CultureInfo.CurrentUICulture.Name
                });
        }
        finally
        {
            _lock.Release();
        }

        return _environment;
    }
}
