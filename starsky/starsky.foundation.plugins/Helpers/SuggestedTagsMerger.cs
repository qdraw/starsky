using System;
using System.Collections.Generic;
using System.Linq;

namespace starsky.foundation.plugins.Helpers;

public static class SuggestedTagsMerger
{
	/// <summary>
	///     Matches the database column FileIndexItem.SuggestedTags (MaxLength 1024)
	/// </summary>
	public const int MaxLength = 1024;

	/// <summary>
	///     Add plugin tags to the comma separated SuggestedTags. A tag is skipped when the photo
	///     already has it (Tags) or the user rejected it (RejectedTags), compared case-insensitive.
	///     Existing suggestions are kept as they are. Tags that do not fit in the column are dropped
	///     whole, a tag is never cut in the middle.
	/// </summary>
	/// <returns>new value for SuggestedTags</returns>
	public static string Merge(string? suggested, IEnumerable<string> pluginTags, string? tags,
		string? rejected)
	{
		var result = Split(suggested);
		var seen = new HashSet<string>(result, StringComparer.OrdinalIgnoreCase);
		var skip = new HashSet<string>(Split(tags).Concat(Split(rejected)),
			StringComparer.OrdinalIgnoreCase);

		foreach ( var tag in pluginTags )
		{
			if ( skip.Contains(tag) || !seen.Add(tag) )
			{
				continue;
			}

			result.Add(tag);
			if ( string.Join(", ", result).Length > MaxLength )
			{
				result.RemoveAt(result.Count - 1);
			}
		}

		return string.Join(", ", result);
	}

	private static List<string> Split(string? value)
	{
		return ( value ?? string.Empty )
			.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
			.ToList();
	}
}
