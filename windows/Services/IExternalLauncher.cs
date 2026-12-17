namespace Starsky.Desktop.Services;

/// <summary>Opens a URL in the user's default browser.</summary>
public interface IExternalLauncher
{
    void Open(string url);
}
