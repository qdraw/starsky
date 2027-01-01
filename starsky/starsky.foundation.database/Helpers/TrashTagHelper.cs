using starsky.foundation.database.Models;
using starsky.foundation.platform.Helpers;

namespace starsky.foundation.database.Helpers;

public static class TrashTagHelper
{
	/// <summary>
	///     Remove the trash keyword and keep the other tags (no database update).
	///     The caller decides whether the tag is outdated.
	/// </summary>
	/// <param name="item">item to change</param>
	/// <returns>true when the item had the trash keyword</returns>
	public static bool RemoveTrashTag(FileIndexItem item)
	{
		var keywords = HashSetHelper.StringToHashSet(item.Tags ?? string.Empty);
		if ( !keywords.Remove(TrashKeyword.TrashKeywordString) )
		{
			return false;
		}

		item.Tags = HashSetHelper.HashSetToString(keywords);
		return true;
	}
}
