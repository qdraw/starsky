namespace Starsky.Desktop.Services;

public interface INavigationService
{
    string GetEffectiveBaseUrl(int? localPort = null);
}
