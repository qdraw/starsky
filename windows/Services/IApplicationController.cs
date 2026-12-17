namespace Starsky.Desktop.Services;

/// <summary>Process-level actions that services must not reach for through <c>Application.Current</c>.</summary>
public interface IApplicationController
{
    void Shutdown();
}
