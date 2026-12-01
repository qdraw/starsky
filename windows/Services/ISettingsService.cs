using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

public interface ISettingsService
{
    DesktopSettings Current { get; }
    DesktopSettings Load();
    void Save(DesktopSettings settings);
    void Save();
}
