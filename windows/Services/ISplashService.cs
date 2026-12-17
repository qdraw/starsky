namespace Starsky.Desktop.Services;

public interface ISplashService
{
    /// <summary>Shows the splash and returns a sink for status text. Call on the UI thread.</summary>
    IProgress<string> Show();

    void Close();
}
