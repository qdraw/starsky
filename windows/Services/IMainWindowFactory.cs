using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

public interface IMainWindowFactory
{
    IMainWindow Create(MainWindowInit init);
}
