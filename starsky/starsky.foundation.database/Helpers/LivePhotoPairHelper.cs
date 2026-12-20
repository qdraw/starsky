using System;
using System.Collections.Generic;
using System.Linq;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Helpers;

namespace starsky.foundation.database.Helpers;

/// <summary>
///     Detects iOS Live Photos: a still (heic/jpg) and a short .mov that share a base name
///     in the same folder.
/// </summary>
/// <remarks>
///     Matching is by name only. Apple's ContentIdentifier and the clip duration are not read, so
///     an unrelated .mov that happens to share the name will be paired as well.
/// </remarks>
public static class LivePhotoPairHelper
{
	private static readonly HashSet<string> StillExtensions =
		new(["heic", "heif", "jpg", "jpeg"], StringComparer.OrdinalIgnoreCase);

	private const string VideoExtension = "mov";

	/// <summary>
	///     Find the .mov that belongs to a still.
	/// </summary>
	/// <param name="item">the item to check</param>
	/// <param name="collectionItems">items in the same folder with the same base name</param>
	/// <returns>file path of the .mov, or null when the item is not part of a pair</returns>
	public static string? FindVideoPath(FileIndexItem item,
		IEnumerable<FileIndexItem> collectionItems)
	{
		if ( item.IsDirectory == true || !IsExtension(item.FileName, StillExtensions) )
		{
			return null;
		}

		var sameCollection = collectionItems
			.Where(p => p.IsDirectory != true &&
						p.ParentDirectory == item.ParentDirectory &&
						p.FileCollectionName == item.FileCollectionName)
			.ToList();

		var videos = sameCollection
			.Where(p => IsExtension(p.FileName, [VideoExtension])).ToList();
		// two stills (e.g. heic and jpg) make it ambiguous which one is the Live Photo
		var stills = sameCollection.Where(p => IsExtension(p.FileName, StillExtensions)).ToList();

		return videos.Count == 1 && stills.Count == 1 ? videos[0].FilePath : null;
	}

	private static bool IsExtension(string? fileName, ICollection<string> extensions)
	{
		if ( string.IsNullOrEmpty(fileName) )
		{
			return false;
		}

		return extensions.Contains(FilenamesHelper.GetFileExtensionWithoutDot(fileName),
			StringComparer.OrdinalIgnoreCase);
	}
}
