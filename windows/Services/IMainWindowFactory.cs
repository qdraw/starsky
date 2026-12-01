using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

public interface IMainWindowFactory
{
    /// <summary>
    /// The window manager is passed in rather than injected: it owns the factory, so injecting it
    /// back would be a construction cycle.
    /// </summary>
    IMainWindow Create(MainWindowInit init, IWindowManager windowManager);
}
