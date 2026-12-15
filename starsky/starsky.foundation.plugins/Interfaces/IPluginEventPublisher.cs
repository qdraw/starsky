using System.Threading.Tasks;
using starsky.foundation.database.Models;

namespace starsky.foundation.plugins.Interfaces;

public interface IPluginEventPublisher
{
	/// <summary>
	///     Tell the plugins that a photo has been imported and its metadata is available.
	///     Never throws and never waits for a plugin: the work is queued
	/// </summary>
	Task PublishPhotoImportedAsync(FileIndexItem? item);
}
