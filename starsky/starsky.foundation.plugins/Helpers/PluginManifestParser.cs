using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using starsky.foundation.plugins.Models;

namespace starsky.foundation.plugins.Helpers;

public static partial class PluginManifestParser
{
	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = false,
		// a typo like "metod" must be an error, not silently ignored
		UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling
			.Disallow,
		AllowTrailingCommas = false,
		ReadCommentHandling = JsonCommentHandling.Disallow,
		MaxDepth = 4
	};

	[GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,63}$")]
	private static partial Regex IdRegex();

	[GeneratedRegex(@"^\d{1,9}\.\d{1,9}\.\d{1,9}(-[0-9A-Za-z.-]{1,32})?(\+[0-9A-Za-z.-]{1,32})?$")]
	private static partial Regex VersionRegex();

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,63}$")]
	private static partial Regex MethodRegex();

	[GeneratedRegex(@"^[a-z][a-z0-9.-]{0,31}$")]
	private static partial Regex CapabilityRegex();

	[GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\.wasm$")]
	private static partial Regex WasmFileRegex();

	/// <summary>
	///     Parse and validate manifest content
	/// </summary>
	/// <returns>manifest, or the list of problems (never both)</returns>
	public static (PluginManifest? Manifest, List<string> Errors) Parse(string? json)
	{
		var errors = new List<string>();
		if ( string.IsNullOrWhiteSpace(json) )
		{
			errors.Add("manifest is empty");
			return ( null, errors );
		}

		if ( Encoding.UTF8.GetByteCount(json) > PluginConstants.MaxManifestBytes )
		{
			errors.Add($"manifest is larger than {PluginConstants.MaxManifestBytes} bytes");
			return ( null, errors );
		}

		PluginManifest? manifest;
		try
		{
			manifest = JsonSerializer.Deserialize<PluginManifest>(json, Options);
		}
		catch ( JsonException exception )
		{
			errors.Add($"manifest is not valid: {exception.Message}");
			return ( null, errors );
		}

		if ( manifest == null )
		{
			errors.Add("manifest is empty");
			return ( null, errors );
		}

		Validate(manifest, errors);
		return errors.Count == 0 ? ( manifest, errors ) : ( null, errors );
	}

	private static void Validate(PluginManifest manifest, List<string> errors)
	{
		if ( manifest.SchemaVersion != PluginConstants.ManifestSchemaVersion )
		{
			errors.Add($"schemaVersion must be {PluginConstants.ManifestSchemaVersion}");
		}

		if ( !IdRegex().IsMatch(manifest.Id) )
		{
			errors.Add("id must match ^[a-z0-9][a-z0-9._-]{0,63}$");
		}

		if ( !VersionRegex().IsMatch(manifest.Version) )
		{
			errors.Add("version must be a semantic version like 1.0.0");
		}

		// a plain file name: no directories, so the module can never point outside the plugin folder
		if ( !WasmFileRegex().IsMatch(manifest.Wasm) || manifest.Wasm.Contains("..") ||
			 manifest.Wasm.IndexOfAny(['/', '\\', ':']) >= 0 )
		{
			errors.Add("wasm must be a plain file name ending with .wasm in the manifest folder");
		}

		if ( manifest.Event != PluginConstants.EventPhotoImportedV1 )
		{
			errors.Add($"event is not supported, use {PluginConstants.EventPhotoImportedV1}");
		}

		if ( !MethodRegex().IsMatch(manifest.Method) )
		{
			errors.Add("method must be an exported function name like suggest_tags");
		}

		ValidateCapabilities(manifest, errors);

		if ( string.Equals(manifest.Method, PluginConstants.AllocExport,
				 StringComparison.Ordinal) ||
			 string.Equals(manifest.Method, PluginConstants.MemoryExport,
				 StringComparison.Ordinal) )
		{
			errors.Add("method can not be the reserved export 'alloc' or 'memory'");
		}
	}

	private static void ValidateCapabilities(PluginManifest manifest, List<string> errors)
	{
		var capabilities = manifest.Capabilities;
		if ( capabilities == null )
		{
			errors.Add("capabilities can not be null, leave it out or use []");
			return;
		}

		if ( capabilities.Count > PluginConstants.MaxCapabilitiesPerManifest )
		{
			errors.Add($"capabilities has more than {PluginConstants.MaxCapabilitiesPerManifest} items");
			return;
		}

		if ( capabilities.Any(c => c == null || !CapabilityRegex().IsMatch(c)) )
		{
			errors.Add("capabilities must be names like http.get (lowercase, digits, '.' and '-')");
		}
		else if ( capabilities.Distinct(StringComparer.Ordinal).Count() != capabilities.Count )
		{
			errors.Add("capabilities can not contain duplicates");
		}
	}

	/// <summary>
	///     Read the manifest from disk, check that the module sits next to it and return the bytes
	/// </summary>
	public static (PluginManifest? Manifest, byte[]? Wasm, List<string> Errors) Load(
		string manifestPath, int maxWasmFileBytes)
	{
		var errors = new List<string>();
		if ( string.IsNullOrWhiteSpace(manifestPath) || !Path.IsPathRooted(manifestPath) )
		{
			errors.Add("manifest path must be an absolute path");
			return ( null, null, errors );
		}

		var manifestInfo = new FileInfo(manifestPath);
		if ( !manifestInfo.Exists )
		{
			errors.Add("manifest file does not exist");
			return ( null, null, errors );
		}

		if ( manifestInfo.Length > PluginConstants.MaxManifestBytes )
		{
			errors.Add($"manifest is larger than {PluginConstants.MaxManifestBytes} bytes");
			return ( null, null, errors );
		}

		var (manifest, parseErrors) = Parse(File.ReadAllText(manifestPath));
		if ( manifest == null )
		{
			return ( null, null, parseErrors );
		}

		var directory = manifestInfo.Directory!.FullName;
		var wasmInfo = new FileInfo(Path.Combine(directory, manifest.Wasm));
		if ( !wasmInfo.Exists )
		{
			errors.Add("wasm file does not exist next to the manifest");
			return ( null, null, errors );
		}

		// a symlink could still point outside the plugin folder
		if ( wasmInfo.LinkTarget != null ||
			 wasmInfo.Directory?.FullName.TrimEnd(Path.DirectorySeparatorChar) !=
			 directory.TrimEnd(Path.DirectorySeparatorChar) )
		{
			errors.Add("wasm file can not be a link");
			return ( null, null, errors );
		}

		if ( wasmInfo.Length > maxWasmFileBytes )
		{
			errors.Add($"wasm file is larger than {maxWasmFileBytes} bytes");
			return ( null, null, errors );
		}

		return ( manifest, File.ReadAllBytes(wasmInfo.FullName), errors );
	}

	public static string Describe(IEnumerable<string> errors)
	{
		return string.Join("; ", errors);
	}
}
