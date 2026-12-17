using starsky.foundation.database.Helpers;
using starsky.foundation.database.Models;
using starsky.foundation.readmeta.Interfaces;

namespace starsky.foundation.metaupdate.Helpers;

public sealed class EnsureInstanceIdHelper(IReadMeta readMeta)
{
	/// <summary>
	///     Add an xmpMM:InstanceID when the item has none. A legacy database row can miss an
	///     id that the file already has: that one is reused and never overwritten.
	/// </summary>
	/// <param name="fileIndexItem">item to update</param>
	/// <param name="comparedNamesList">names of changed fields</param>
	/// <returns>list (copy) including instanceid when it must be written to the file</returns>
	internal async Task<List<string>> EnsureAsync(FileIndexItem fileIndexItem,
		List<string> comparedNamesList)
	{
		if ( !string.IsNullOrWhiteSpace(fileIndexItem.InstanceId) )
		{
			return comparedNamesList;
		}

		// the merged read already prefers the sidecar xmp for RAW files (the file ExifTool writes to)
		var existingId = ( await readMeta.ReadExifAndXmpFromFileAsync(fileIndexItem.FilePath!) )
			?.InstanceId;
		if ( !string.IsNullOrWhiteSpace(existingId) )
		{
			fileIndexItem.InstanceId = existingId;
			return comparedNamesList;
		}

		fileIndexItem.InstanceId = InstanceId.CreateNewInstanceId();
		return [.. comparedNamesList, nameof(FileIndexItem.InstanceId).ToLowerInvariant()];
	}
}
