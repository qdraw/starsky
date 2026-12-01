namespace Starsky.Desktop.Services;

public class NavigationService(ISettingsService settings) : INavigationService
{
	public static bool IsAllowedOrigin(Uri uri, string baseUrl)
    {
        if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
	        return true;
        }

        return !string.IsNullOrEmpty(baseUrl) && Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
                                              && uri.Host.Equals(baseUri.Host, StringComparison.OrdinalIgnoreCase)
                                              && IsSameSite(uri, baseUri);
    }

    // A server behind a proxy often redirects https://host to http://host/account/login. That is
    // still the same site, so a scheme change on default ports must stay in the window.
    private static bool IsSameSite(Uri uri, Uri baseUri)
    {
        if (uri.Scheme.Equals(baseUri.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return uri.Port == baseUri.Port;
        }

        return uri.IsDefaultPort && baseUri.IsDefaultPort
               && IsWebScheme(uri) && IsWebScheme(baseUri);
    }

    private static bool IsWebScheme(Uri uri) => uri.Scheme is "http" or "https";

    public static string BuildStartUrl(string baseUrl, string? route)
    {
        var cleanBase = baseUrl.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(route))
        {
	        route = "?f=/";
        }

        if (!route.StartsWith('/') && !route.StartsWith('?'))
        {
	        route = "/" + route;
        }

        return cleanBase + route;
    }

    public string GetEffectiveBaseUrl(int? localPort = null)
    {
        if (settings.Current.Mode == Models.RuntimeMode.Local && localPort.HasValue)
        {
	        return $"http://localhost:{localPort.Value}";
        }

        return settings.Current.RemoteBaseUrl.TrimEnd('/');
    }
}
