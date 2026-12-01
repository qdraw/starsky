using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

public interface IRoutePersistenceService
{
    List<SavedWindowState> GetRoutes();
    void SaveRoute(int index, string route, SavedWindowState? geometry = null);
    void RemoveRoute(int index);
    void SaveAll(IReadOnlyList<SavedWindowState> states);
    void ClearAll();
}
