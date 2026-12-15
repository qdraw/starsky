using starsky.foundation.worker.Interfaces;

namespace starsky.foundation.plugins.Interfaces;

/// <summary>
///     Own queue for plugin events: a slow plugin must not hold up syncs and metadata updates
///     that share the update queue
/// </summary>
public interface IPluginBackgroundTaskQueue : IBaseBackgroundTaskQueue
{
	// nothing here since its inherited
}
