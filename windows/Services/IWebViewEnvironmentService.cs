using Microsoft.Web.WebView2.Core;

namespace Starsky.Desktop.Services;

public interface IWebViewEnvironmentService
{
    Task<CoreWebView2Environment> GetEnvironmentAsync();
}
