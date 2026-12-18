using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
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
	                               --tenant <id>             Accepted like the other tools, but has no effect:
	                                                         the hash only depends on the file content
	                               -h, --help                Show this help
	                               --version                 Show the version

	                             Output (tab separated): mode, hash, real (true/false), path
	                             A hash with real=false is a random fallback (missing file or timeout).

	                             Exit codes: 0 ok, 1 a file is missing or has no real hash, 2 invalid arguments
	                             """;

	private readonly TextWriter _error;
	private readonly IStorage _hostStorage;
	private readonly IWebLogger _logger;
	private readonly TextWriter _output;

	public FileHashCommandLineService(IStorage hostStorage, IWebLogger logger,
		TextWriter output, TextWriter error)
	{
		_hostStorage = hostStorage;
		_logger = logger;
		_output = output;
		_error = error;
	}

	public int Run(string[] args)
	{
		if ( args.Any(a => a is "-h" or "--help") )
		{
			_output.WriteLine(Usage);
			return ExitOk;
		}

		if ( args.Contains("--version") )
		{
			_output.WriteLine(new AppSettings().AppVersion);
			return ExitOk;
		}

		if ( !TryParse(args, out var options, out var parseError) )
		{
			_error.WriteLine(parseError);
			_error.WriteLine(Usage);
			return ExitUsage;
		}

		var files = ExpandPaths(options.Paths, options.Recursive, out var missingPath);
				var modes = options.Mode == "both" ? new[] { "subpath", "host" } : new[] { options.Mode };

		var results = new List<HashResult>();
		foreach ( var file in files )
		{
			results.AddRange(modes.Select(mode => Calculate(mode, file)));
		}

		Write(results, options.Json, _output);

		return missingPath || results.Any(r => !r.Real) ? ExitFileFailed : ExitOk;
	}

	private static bool TryParse(string[] args, out FileHashOptions options, out string errorMessage)
	{
		var mode = "subpath";
		var recursive = false;
		var json = false;
		var paths = new List<string>();
		options = new FileHashOptions(mode, recursive, json, paths);
		errorMessage = string.Empty;

		var queue = new Queue<string>(args);
		while ( queue.Count > 0 )
		{
			var arg = queue.Dequeue();
			switch ( arg )
			{
				case "--mode":
					if ( !queue.TryDequeue(out var value) ||
					     value is not ( "subpath" or "host" or "both" ) )
					{
						errorMessage = "--mode needs one of: subpath, host, both";
						return false;
					}

					mode = value;
					break;
				case "-r" or "--recursive":
					recursive = true;
					break;
				case "--json":
					json = true;
					break;
				case "--tenant":
					// no database or tenant storage is used: validated and ignored, so a script
					// can pass --tenant to every tool
					if ( !queue.TryDequeue(out var tenant) || !TenantIdHelper.IsValid(tenant) )
					{
						errorMessage =
							"--tenant needs a tenant id: lowercase letters, digits and dashes";
						return false;
					}

					break;
				default:
					if ( arg.StartsWith('-') && arg.Length > 1 )
					{
						errorMessage = $"Unknown option: {arg}";
						return false;
					}

					paths.Add(arg);
					break;
			}
		}

		if ( paths.Count == 0 )
		{
			errorMessage = "No file or directory given";
			return false;
		}

		options = new FileHashOptions(mode, recursive, json, paths);
		return true;
	}

	private List<string> ExpandPaths(IEnumerable<string> paths, bool recursive,
		out bool missingPath)
	{
		var missing = false;
		var files = new List<string>();
		foreach ( var path in paths )
		{
			var full = Path.GetFullPath(path);
			if ( _hostStorage.ExistFolder(full) )
			{
				// the recursive listing also contains the (sub) directories
				var inFolder = recursive
					? _hostStorage.GetAllFilesInDirectoryRecursive(full)
						.Where(_hostStorage.ExistFile)
					: _hostStorage.GetAllFilesInDirectory(full);
				files.AddRange(inFolder.OrderBy(f => f, StringComparer.Ordinal));
				continue;
			}

			if ( !_hostStorage.ExistFile(full) )
			{
				// still listed: the hash is a random fallback with real=false
				_error.WriteLine($"Not found: {path}");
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
			storage = _hostStorage;
			subPath = full;
		}
		else
		{
			var settings = new AppSettings { StorageFolder = Path.GetDirectoryName(full)! };
			storage = new StorageSubPathFilesystem(settings, _logger);
			subPath = Path.AltDirectorySeparatorChar + Path.GetFileName(full);
		}

		var result = new FileHash(storage, _logger).GetHashCode(subPath, null);
		return new HashResult { Mode = mode, Hash = result.Key, Real = result.Value, Path = full };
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
}
