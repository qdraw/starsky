using System;
using System.Linq;
using System.Threading.Tasks;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Helpers;
using starsky.foundation.storage.Interfaces;

namespace starsky.foundation.sync.Helpers;

/// <summary>
///     Files with the same name share one xmp sidecar (e.g. a .heic and a .mov)
/// </summary>
public static class SharedXmpSidecar
{
	/// <summary>
	///     Whether the trash tag in the sidecar can belong to another file. A neighbour that is
	///     not in the database counts too, the sidecar is then the only place that knows it is
	///     trashed.
	/// </summary>
	/// <param name="subPath">path of the file, not of the sidecar</param>
	/// <param name="storage">sub path storage</param>
	/// <param name="query">database</param>
	/// <returns>true when a neighbour is trashed or unknown</returns>
	public static async Task<bool> IsUsedByOtherTrashedFileAsync(string subPath,
		IStorage storage, IQuery query)
	{
		var xmpSubPath = ExtensionRolesHelper.ReplaceExtensionWithXmp(subPath);
		var neighbours = storage
			.GetAllFilesInDirectory(FilenamesHelper.GetParentPath(subPath))
			.Where(p => p != subPath &&
						ExtensionRolesHelper.IsExtensionForceXmp(p) &&
						!ExtensionRolesHelper.IsExtensionSidecar(p) &&
						string.Equals(ExtensionRolesHelper.ReplaceExtensionWithXmp(p),
							xmpSubPath, StringComparison.OrdinalIgnoreCase));

		foreach ( var neighbour in neighbours )
		{
			var item = await query.GetObjectByFilePathAsync(neighbour);
			if ( item == null ||
				 item.Tags?.Contains(TrashKeyword.TrashKeywordString) == true )
			{
				return true;
			}
		}

		return false;
	}
}
