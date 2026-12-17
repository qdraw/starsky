using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Services;

namespace starsky.foundation.http.Streaming;

/// <summary>
///     Replaces uploaded .zip files by the supported files inside, with limits
///     against zip bombs, zip-slip and high memory usage.
/// </summary>
public static class ZipExpandHelper
{
	public const int MaxEntries = 10_000;

	/// <summary>
	///     Max uncompressed size of the whole archive (really written bytes, headers are not trusted)
	/// </summary>
	public const long MaxTotalUncompressedBytes = 10L * 1024 * 1024 * 1024;

	public const long MaxEntryUncompressedBytes = 2L * 1024 * 1024 * 1024;

	/// <summary>
	///     Photos/videos are already compressed, so a high ratio is suspicious
	/// </summary>
	public const int MaxCompressionRatio = 100;

	/// <summary>
	///     Ratio is only checked above this size, small text files can compress very well
	/// </summary>
	private const long RatioCheckMinimumBytes = 1024 * 1024;

	private const int BufferSize = 81920;

	public static bool IsZip(string path)
	{
		return string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	///     Expand every zip in the list; other paths are kept as is.
	///     Each extracted file gets its own 'stream_' folder (the callers delete per file folder).
	/// </summary>
	/// <exception cref="InvalidDataException">when the zip is unsafe or invalid</exception>
	public static async Task<List<string>> ExpandAsync(List<string> tempPaths,
		AppSettings appSettings, CancellationToken cancellationToken = default)
	{
		var result = new List<string>();
		foreach ( var path in tempPaths )
		{
			if ( !IsZip(path) )
			{
				result.Add(path);
				continue;
			}

			try
			{
				result.AddRange(await ExtractAsync(path, appSettings, cancellationToken));
			}
			catch
			{
				// do not leave half extracted files or the other uploads behind
				foreach ( var leftover in result.Concat(tempPaths) )
				{
					DeleteWithParent(leftover);
				}

				throw;
			}
			finally
			{
				DeleteWithParent(path);
			}
		}

		return result;
	}

	private static async Task<List<string>> ExtractAsync(string zipPath, AppSettings appSettings,
		CancellationToken cancellationToken)
	{
		var extracted = new List<string>();
		long totalWritten = 0;

		try
		{
			// opens from disk and reads the central directory only; entries are streamed
			await using var archive = await ZipFile.OpenReadAsync(zipPath, cancellationToken);

			if ( archive.Entries.Count > MaxEntries )
			{
				throw new InvalidDataException("zip has too many entries");
			}

			var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach ( var entry in archive.Entries )
			{
				var safeName = SafeEntryName(entry);
				if ( safeName == null )
				{
					continue;
				}

				ValidateEntrySize(entry, totalWritten);

				safeName = MakeUnique(safeName, usedNames);

				var folder = Path.Combine(appSettings.TempFolder,
					"stream_" + Base32.Encode(FileHash.GenerateRandomBytes(4)));
				Directory.CreateDirectory(folder);
				var outputPath = Path.Combine(folder, safeName);
				extracted.Add(outputPath);

				// the real number of bytes is what counts: stop reading when the limit is reached
				var remainingTotal = MaxTotalUncompressedBytes - totalWritten;
				var limit = Math.Min(MaxEntryUncompressedBytes, remainingTotal);

				await using var input = await entry.OpenAsync(cancellationToken);
				await using var output = new FileStream(outputPath, FileMode.CreateNew,
					FileAccess.Write, FileShare.None, BufferSize, true);
				var written = await CopyWithLimitAsync(input, output, limit, cancellationToken);
				totalWritten += written;
			}
		}
		catch ( Exception ex )
		{
			// a rewrap would skip a second catch block, so clean up first
			foreach ( var file in extracted )
			{
				DeleteWithParent(file);
			}

			if ( ex is InvalidDataException or OperationCanceledException or IOException )
			{
				throw;
			}

			throw new InvalidDataException("zip could not be read", ex);
		}

		return extracted;
	}

	/// <summary>
	///     Flatten: only the last name part is used, so '../' and absolute paths
	///     inside the archive can never write outside the temp folder.
	///     Nested zips are skipped on purpose (recursive zip bombs)
	/// </summary>
	/// <returns>the safe name, or null when the entry must be skipped</returns>
	private static string? SafeEntryName(ZipArchiveEntry entry)
	{
		// folder entry
		if ( string.IsNullOrEmpty(entry.Name) )
		{
			return null;
		}

		var safeName = ChunkedUploadHelper.SafeFileName(entry.Name);
		var skip = IsZip(safeName) ||
				   entry.Name.StartsWith('.') ||
				   entry.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal) ||
				   !ExtensionRolesHelper.IsExtensionSyncSupported(safeName);
		return skip ? null : safeName;
	}

	internal static void ValidateEntrySize(ZipArchiveEntry entry, long totalWritten,
		long maxEntryBytes = MaxEntryUncompressedBytes,
		long maxTotalBytes = MaxTotalUncompressedBytes)
	{
		// declared sizes can be forged, so these are only an early exit
		if ( entry.Length > maxEntryBytes ||
			 totalWritten + entry.Length > maxTotalBytes )
		{
			throw new InvalidDataException("zip is too large when extracted");
		}

		if ( entry.Length > RatioCheckMinimumBytes &&
			 entry.CompressedLength > 0 &&
			 entry.Length / entry.CompressedLength > MaxCompressionRatio )
		{
			throw new InvalidDataException("zip compression ratio is suspicious");
		}
	}

	internal static async Task<long> CopyWithLimitAsync(Stream input, Stream output, long limit,
		CancellationToken cancellationToken)
	{
		var buffer = new byte[BufferSize];
		long written = 0;
		int read;
		while ( ( read = await input.ReadAsync(buffer, cancellationToken) ) > 0 )
		{
			written += read;
			if ( written > limit )
			{
				throw new InvalidDataException("zip is too large when extracted");
			}

			await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
		}

		return written;
	}

	private static string MakeUnique(string name, HashSet<string> used)
	{
		var candidate = name;
		var counter = 1;
		while ( !used.Add(candidate) )
		{
			candidate = $"{Path.GetFileNameWithoutExtension(name)}_{counter++}" +
						Path.GetExtension(name);
		}

		return candidate;
	}

	internal static void DeleteWithParent(string filePath)
	{
		try
		{
			if ( File.Exists(filePath) )
			{
				File.Delete(filePath);
			}

			var parent = Directory.GetParent(filePath)?.FullName;
			if ( !string.IsNullOrEmpty(parent) &&
				 Path.GetFileName(parent).StartsWith("stream_", StringComparison.Ordinal) &&
				 Directory.Exists(parent) )
			{
				Directory.Delete(parent, true);
			}
		}
		catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
		{
			// best effort only
		}
	}
}
