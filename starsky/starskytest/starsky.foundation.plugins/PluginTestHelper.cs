using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;
using starskytest.FakeMocks;
using Wasmtime;

namespace starskytest.starsky.foundation.plugins;

/// <summary>
///     Builds small plugins in the WebAssembly text format and writes them to a temp folder
/// </summary>
internal static class PluginTestHelper
{
	public const string ValidOutput = "{\"schemaVersion\":1,\"tags\":[\"beach\",\"sunset\"]}";

	public const string SuggestTagsSignature =
		"(func (export \"suggest_tags\") (param i32 i32) (result i64)";

	private static string WatString(string value)
	{
		return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
	}

	/// <summary>
	///     A module with the memory, alloc and a data segment with the output at 1024.
	/// </summary>
	/// <param name="output">static output that is placed at 1024</param>
	/// <param name="methodBody">body of suggest_tags, default returns the static output</param>
	/// <param name="top">extra top level declarations, for example imports</param>
	/// <param name="memoryPages">initial memory size in 64KiB pages</param>
	public static string Wat(string output = ValidOutput, string? methodBody = null,
		string top = "", int memoryPages = 1, bool includeAlloc = true)
	{
		var length = Encoding.UTF8.GetByteCount(output);
		var packed = ( 1024L << 32 ) | ( uint ) length;
		methodBody ??= $"(i64.const {packed})";
		var alloc = includeAlloc
			? """
			  (global $heap (mut i32) (i32.const 4096))
			  (func (export "alloc") (param $s i32) (result i32) (local $p i32)
			    (local.set $p (global.get $heap))
			    (global.set $heap (i32.add (global.get $heap) (local.get $s)))
			    (local.get $p))
			  """
			: string.Empty;
		return $"""
				(module
				  {top}
				  (memory (export "memory") {memoryPages})
				  (data (i32.const 1024) "{WatString(output)}")
				  {alloc}
				  {SuggestTagsSignature} {methodBody}))
				""";
	}

	public static byte[] Compile(string wat)
	{
		return Module.ConvertText(wat);
	}

	public static PluginLimits Limits(Action<AppSettingsPluginsModel>? change = null)
	{
		var settings = new AppSettingsPluginsModel();
		change?.Invoke(settings);
		return PluginLimits.From(settings);
	}

	public static WasmPluginSandbox Sandbox(string wat, PluginLimits? limits = null,
		string method = "suggest_tags")
	{
		return new WasmPluginSandbox(Compile(wat), method, limits ?? Limits());
	}

	public static string ManifestJson(string id = "test-plugin", string wasm = "plugin.wasm",
		string version = "1.0.0", string method = "suggest_tags",
		string eventName = PluginConstants.EventPhotoImportedV1)
	{
		return $$"""
				 {"schemaVersion":1,"id":"{{id}}","version":"{{version}}","wasm":"{{wasm}}","event":"{{eventName}}","method":"{{method}}"}
				 """;
	}

	/// <summary>
	///     Write manifest + wasm to a new temp folder
	/// </summary>
	/// <returns>full path of the manifest</returns>
	public static string WritePlugin(string? manifestJson, byte[]? wasm, string? wasmName = null)
	{
		var folder = Path.Combine(Path.GetTempPath(), "starsky-plugin-test-" + Guid.NewGuid());
		Directory.CreateDirectory(folder);
		var manifestPath = Path.Combine(folder, "plugin.json");
		File.WriteAllText(manifestPath, manifestJson ?? ManifestJson());
		if ( wasm != null )
		{
			File.WriteAllBytes(Path.Combine(folder, wasmName ?? "plugin.wasm"), wasm);
		}

		return manifestPath;
	}

	public static void Cleanup(params string[] manifestPaths)
	{
		foreach ( var folder in manifestPaths.Select(Path.GetDirectoryName)
					 .Where(p => p != null && Directory.Exists(p)) )
		{
			Directory.Delete(folder!, true);
		}
	}

	public static AppSettings Settings(bool enabled, params string[] manifestPaths)
	{
		return Settings(enabled, null, manifestPaths);
	}

	public static AppSettings Settings(bool enabled, Action<AppSettingsPluginsModel>? change,
		params string[] manifestPaths)
	{
		var settings = new AppSettings
		{
			Plugins = new AppSettingsPluginsModel
			{
				Enabled = enabled,
				Items = manifestPaths
					.Select(p => new AppSettingsPluginEntry { ManifestPath = p }).ToList()
			}
		};
		change?.Invoke(settings.Plugins);
		return settings;
	}

	public static PluginRegistry Registry(AppSettings settings, FakeIWebLogger? logger = null)
	{
		var registry = new PluginRegistry(settings, logger ?? new FakeIWebLogger());
		registry.Load();
		return registry;
	}

	public static string EventJson(string hash = "HASH1", string path = "/2024/photo.jpg",
		string tagsJson = "[]", string fileName = "photo.jpg", int width = 1,
		int height = 1)
	{
		return $$$"""
				 {"schemaVersion":1,"event":"photo.imported.v1","eventId":"{{{Guid.NewGuid()}}}","occurredAtUtc":"2024-01-01T00:00:00Z","photo":{"fileHash":"{{{hash}}}","filePath":"{{{path}}}","fileName":"{{{fileName}}}","imageFormat":"jpg","imageWidth":{{{width}}},"imageHeight":{{{height}}},"dateTime":"2024-01-01T00:00:00","make":"","model":"","title":"","description":"","tags":{{{tagsJson}}} } }
				 """;
	}

	public static List<string> TempFoldersLeft()
	{
		return Directory.GetDirectories(Path.GetTempPath(), "starsky-plugin-test-*").ToList();
	}
}
