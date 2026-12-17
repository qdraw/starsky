using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Services;
using starsky.foundation.storage.Storage;

namespace starskyfilehashcli;

/// <summary>
///     Prints the Starsky FileHash (base32 MD5) of files, using the real FileHash class.
///     Used to verify ports of the algorithm, see developer-guide/flows/file-hash
/// </summary>
public class FileHashCommandLineService : IFileHashCommandLineService
{
	public const int ExitOk = 0;

	/// <summary>
	///     At least one file is missing or did not get a real hash (random fallback)
	/// </summary>
	public const int ExitFileFailed = 1;

	public const int ExitUsage = 2;

	private const string Usage = """
	                             Usage: starskyfilehashcli [options] <file-or-directory>...

	                             Prints the Starsky FileHash (base32 MD5) of files.

	                             Options:
	                               --mode subpath|host|both  Storage back-end used to read the file (default: subpath)
	                                                         subpath: zero-padded prefix, as used for the library
	                                                         host:    unpadded prefix, as used for full host paths
	                               -r, --recursive           Include files in sub directories
	                               --json                    Output a JSON array instead of tab separated lines
	                               -h, --help                Show this help
	                               --version                 Show the version

	                             Output (tab separated): mode, hash, real (true/false), path
	                             A hash with real=false is a random fallback (missing file or timeout).

	                             Exit codes: 0 ok, 1 a file is missing or has no real hash, 2 invalid arguments
	                             """;

	private readonly TextWriter _error;
	private readonly IWebLogger _logger;
	private readonly TextWriter _output;

	public FileHashCommandLineService(IWebLogger logger, TextWriter output, TextWriter error)
	{
		_logger = logger;
		_output = output;
		_error = error;
	}

	public int Run(string[] args)
	{
		var output = _output;
		var error = _error;
		if ( args.Any(a => a is "-h" or "--help") )
		{
			output.WriteLine(Usage);
			return ExitOk;
		}

		if ( args.Contains("--version") )
		{
			output.WriteLine(GetVersion());
			return ExitOk;
		}

		if ( !TryParse(args, out var options, out var parseError) )
		{
			error.WriteLine(parseError);
			error.WriteLine(Usage);
			return ExitUsage;
		}

		var files = ExpandPaths(options.Paths, options.Recursive, error, out var missingPath);
				var modes = options.Mode == "both" ? new[] { "subpath", "host" } : new[] { options.Mode };

		var results = new List<HashResult>();
		foreach ( var file in files )
		{
			results.AddRange(modes.Select(mode => Calculate(mode, file)));
		}

		Write(results, options.Json, output);

		return missingPath || results.Any(r => !r.Real) ? ExitFileFailed : ExitOk;
	}

	private sealed record Options(string Mode, bool Recursive, bool Json, List<string> Paths);

	public sealed record HashResult(string Mode, string Hash, bool Real, string Path);

	private static bool TryParse(string[] args, out Options options, out string errorMessage)
	{
		var mode = "subpath";
		var recursive = false;
		var json = false;
		var paths = new List<string>();
		options = new Options(mode, recursive, json, paths);
		errorMessage = string.Empty;

		for ( var i = 0; i < args.Length; i++ )
		{
			switch ( args[i] )
			{
				case "--mode":
					if ( i + 1 >= args.Length || args[i + 1] is not ("subpath" or "host" or "both") )
					{
						errorMessage = "--mode needs one of: subpath, host, both";
						return false;
					}

					mode = args[++i];
					break;
				case "-r" or "--recursive":
					recursive = true;
					break;
				case "--json":
					json = true;
					break;
				default:
					if ( args[i].StartsWith('-') && args[i].Length > 1 )
					{
						errorMessage = $"Unknown option: {args[i]}";
						return false;
					}

					paths.Add(args[i]);
					break;
			}
		}

		if ( paths.Count == 0 )
		{
			errorMessage = "No file or directory given";
			return false;
		}

		options = new Options(mode, recursive, json, paths);
		return true;
	}

	private static List<string> ExpandPaths(IEnumerable<string> paths, bool recursive,
		TextWriter error, out bool missingPath)
	{
		var missing = false;
		var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
		var files = new List<string>();
		foreach ( var path in paths )
		{
			if ( Directory.Exists(path) )
			{
				files.AddRange(Directory.GetFiles(path, "*", searchOption)
					.OrderBy(f => f, StringComparer.Ordinal));
				continue;
			}

			if ( !File.Exists(path) )
			{
				// still listed: the hash is a random fallback with real=false
				error.WriteLine($"Not found: {path}");
				missing = true;
			}

			files.Add(path);
		}

		missingPath = missing;
		return files;
	}

	private HashResult Calculate(string mode, string file)
	{
		var full = Path.GetFullPath(file);
		IStorage storage;
		string subPath;
		if ( mode == "host" )
		{
			storage = new StorageHostFullPathFilesystem(_logger);
			subPath = full;
		}
		else
		{
			var settings = new AppSettings { StorageFolder = Path.GetDirectoryName(full)! };
			storage = new StorageSubPathFilesystem(settings, _logger);
			subPath = "/" + Path.GetFileName(full);
		}

		var result = new FileHash(storage, _logger).GetHashCode(subPath, null);
		return new HashResult(mode, result.Key, result.Value, full);
	}

	private static void Write(List<HashResult> results, bool json, TextWriter output)
	{
		if ( json )
		{
			output.WriteLine(JsonSerializer.Serialize(results,
				HashResultJsonContext.Default.ListHashResult));
			return;
		}

		foreach ( var r in results )
		{
			output.WriteLine($"{r.Mode}\t{r.Hash}\t{r.Real.ToString().ToLowerInvariant()}\t{r.Path}");
		}
	}

	private static string GetVersion()
	{
		return typeof(FileHashCommandLineService).Assembly
			.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
			.Split('+')[0] ?? "unknown";
	}
}

// source generated: reflection based serialization does not work with trimming/AOT
[JsonSourceGenerationOptions(WriteIndented = true,
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<FileHashCommandLineService.HashResult>))]
internal sealed partial class HashResultJsonContext : JsonSerializerContext
{
}
