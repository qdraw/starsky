using System;
using System.Collections.Generic;
using System.Text.Json;
using starsky.foundation.plugins.Models;

namespace starsky.foundation.plugins.Helpers;

/// <summary>
///     Strict validation of what a plugin returned. Anything unexpected is rejected as a whole,
///     there is no 'best effort' repair of untrusted output
/// </summary>
public static class PluginOutputParser
{
	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling
			.Disallow,
		MaxDepth = 4
	};

	/// <exception cref="PluginException">InvalidOutput</exception>
	public static string[] ParseTags(ReadOnlySpan<byte> output, PluginLimits limits)
	{
		PluginTagsOutputV1? parsed;
		try
		{
			parsed = JsonSerializer.Deserialize<PluginTagsOutputV1>(output, Options);
		}
		catch ( JsonException exception )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput,
				"output is not valid JSON for this schema", exception);
		}

		if ( parsed is not { SchemaVersion: PluginConstants.OutputSchemaVersion } )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput,
				$"output schemaVersion must be {PluginConstants.OutputSchemaVersion}");
		}

		if ( parsed.Tags == null )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput, "output has no tags array");
		}

		if ( parsed.Tags.Length > limits.MaxTagsPerResult )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput,
				$"output has more than {limits.MaxTagsPerResult} tags");
		}

		var result = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach ( var raw in parsed.Tags )
		{
			var tag = NormalizeTag(raw, limits.MaxTagLength);
			if ( seen.Add(tag) )
			{
				result.Add(tag);
			}
		}

		return [.. result];
	}

	private static string NormalizeTag(string? raw, int maxLength)
	{
		var tag = raw?.Trim();
		if ( string.IsNullOrEmpty(tag) )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput, "output has an empty tag");
		}

		if ( tag.Length > maxLength )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput,
				$"output has a tag longer than {maxLength} characters");
		}

		// ',' and ';' are separators in the Starsky tags field
		foreach ( var c in tag )
		{
			if ( char.IsControl(c) || c is ',' or ';' )
			{
				throw new PluginException(PluginErrorKind.InvalidOutput,
					"output has a tag with a control character or separator");
			}
		}

		return tag;
	}
}
