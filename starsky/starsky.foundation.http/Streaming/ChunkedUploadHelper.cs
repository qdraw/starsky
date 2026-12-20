using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.platform.Helpers.Slug;
using starsky.foundation.platform.Models;
using starsky.foundation.storage.Services;

namespace starsky.foundation.http.Streaming;

/// <summary>
///     Reassembles files that are uploaded in multiple requests.
///     Needed because some proxies (e.g. Cloudflare) limit a single request to 100 MB.
/// </summary>
public static class ChunkedUploadHelper
{
	/// <summary>
	///     Keep below the proxy limit of 100 MB (100_000_000 bytes)
	/// </summary>
	public const long MaxChunkBytes = 100_000_000;

	public const int MaxChunks = 1000;

	/// <summary>
	///     The merged file is never held in memory, so this only protects the disk
	/// </summary>
	public const long MaxTotalBytes = 20L * 1024 * 1024 * 1024;

	/// <summary>
	///     Unfinished uploads one user can have at the same time (each can hold up to MaxTotalBytes)
	/// </summary>
	public const int MaxActiveUploadsPerOwner = 10;

	private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

	// The id is used in a folder name: only allow a strict set to avoid path traversal
	private static readonly Regex UploadIdRegex = new(@"^[a-zA-Z0-9_-]{8,64}\z",
		RegexOptions.None, TimeSpan.FromMilliseconds(100));

	public static bool IsValidUploadId(string? uploadId)
	{
		return !string.IsNullOrEmpty(uploadId) && UploadIdRegex.IsMatch(uploadId);
	}

	private static readonly Regex Sha256HexRegex = new(@"^[a-fA-F0-9]{64}\z",
		RegexOptions.None, TimeSpan.FromMilliseconds(100));

	private static string Hash(string value, int length)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..length];
	}

	private static string OwnerPrefix(string owner)
	{
		return "chunks_" + Hash(owner, 16) + "_";
	}

	/// <summary>
	///     The folder is scoped to the user and the destination, so another user who knows or
	///     guesses the upload id can not add chunks to it, and the destination can not change
	///     between chunks. The hash keeps the folder name free of user input.
	/// </summary>
	private static string ChunkFolder(AppSettings appSettings, string uploadId, string owner,
		string destination)
	{
		return Path.Combine(appSettings.TempFolder,
			OwnerPrefix(owner) + Hash(destination + "\n" + uploadId, 32));
	}

	/// <summary>
	///     Bytes already stored in this folder, without the chunk that is being (re)written
	/// </summary>
	private static long StoredBytesExcept(string folder, int index)
	{
		var skip = $"{index:D6}.part";
		return Directory.GetFiles(folder, "*.part")
			.Where(p => Path.GetFileName(p) != skip)
			.Sum(p => new FileInfo(p).Length);
	}

	/// <summary>
	///     Store one chunk. Resending the same chunk overwrites it (safe to retry).
	/// </summary>
	public static async Task<ChunkedUploadResult> AddChunkAsync(AppSettings appSettings,
		Stream chunkBody, ChunkInfo chunk, CancellationToken cancellationToken = default)
	{
		var invalid = Validate(chunk);
		if ( invalid != null )
		{
			return invalid;
		}

		RemoveStaleChunkFolders(appSettings);

		var folder = ChunkFolder(appSettings, chunk.UploadId, chunk.Owner, chunk.Destination);
		if ( !Directory.Exists(folder) && ActiveUploads(appSettings, chunk.Owner) >=
			MaxActiveUploadsPerOwner )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.TooManyUploads,
				"too many unfinished uploads");
		}

		Directory.CreateDirectory(folder);

		var stored = await StoreChunkAsync(folder, chunk, chunkBody, cancellationToken);
		if ( stored != null )
		{
			return stored;
		}

		// only count the parts that belong to this total, older attempts can leave others
		var total = chunk.Total;
		var received = StoredPartIndexes(folder).Count(i => i < total);
		if ( received < total )
		{
			return new ChunkedUploadResult
			{
				Status = ChunkedUploadStatus.Incomplete,
				Received = received,
				Total = total
			};
		}

		// Required to verify the merged file. Checked before the merge, so the stored
		// chunks stay and the client can resend this last chunk with the header.
		if ( string.IsNullOrWhiteSpace(chunk.ExpectedSha256) )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.BadRequest,
				"'file-sha256' header is required on the last chunk");
		}

		return await MergeAsync(appSettings, folder, total,
			new MergeExpectation(chunk.FileName, chunk.ExpectedFileSize, chunk.ExpectedSha256),
			cancellationToken);
	}

	/// <summary>
	///     Indexes of the stored chunks, sorted. Driven by the files on disk instead of a loop
	///     up to the total, because the total comes from a request header.
	/// </summary>
	private static List<int> StoredPartIndexes(string folder)
	{
		return Directory.GetFiles(folder, "??????.part")
			.Select(p => Path.GetFileNameWithoutExtension(p))
			.Where(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out _))
			.Select(n => int.Parse(n, CultureInfo.InvariantCulture))
			.Order().ToList();
	}

	private static ChunkedUploadResult? Validate(ChunkInfo chunk)
	{
		if ( !IsValidUploadId(chunk.UploadId) )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.BadRequest, "invalid upload id");
		}

		if ( chunk.Total is < 1 or > MaxChunks || chunk.Index < 0 ||
			 chunk.Index >= chunk.Total )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.BadRequest,
				"invalid chunk index or total");
		}

		// A malformed value is rejected on any chunk, so the client finds out early
		if ( !string.IsNullOrWhiteSpace(chunk.ExpectedSha256) &&
			 !Sha256HexRegex.IsMatch(chunk.ExpectedSha256.Trim()) )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.BadRequest,
				"'file-sha256' must be 64 hexadecimal characters");
		}

		return chunk.ExpectedFileSize is < 0 or > MaxTotalBytes
			? ChunkedUploadResult.Fail(ChunkedUploadStatus.TooLarge, "file too large")
			: null;
	}

	private static int ActiveUploads(AppSettings appSettings, string owner)
	{
		return Directory.GetDirectories(appSettings.TempFolder, OwnerPrefix(owner) + "*").Length;
	}

	/// <summary>
	///     Writes the chunk to disk
	/// </summary>
	/// <returns>null when stored, otherwise the result to return to the client</returns>
	internal static async Task<ChunkedUploadResult?> StoreChunkAsync(string folder, ChunkInfo chunk,
		Stream chunkBody, CancellationToken cancellationToken,
		long maxChunkBytes = MaxChunkBytes)
	{
		// The total is enforced while storing, otherwise 1000 chunks of 100 MB would
		// fill the disk before the merge rejects the file
		var allowed = Math.Min(maxChunkBytes,
			MaxTotalBytes - StoredBytesExcept(folder, chunk.Index));

		// write to a temp name so a half-written chunk never counts as received
		var partPath = Path.Combine(folder, $"{chunk.Index:D6}.part");
		var writingPath = partPath + ".writing";
		try
		{
			await using ( var fileStream = new FileStream(writingPath, FileMode.Create,
							 FileAccess.Write, FileShare.None, 81920, true) )
			{
				var copied = allowed > 0 && await CopyLimitedAsync(chunkBody, fileStream,
					allowed, cancellationToken);
				if ( !copied )
				{
					fileStream.Close();
					File.Delete(writingPath);
					if ( allowed < maxChunkBytes )
					{
						// the upload can never fit: free the disk space now
						CleanupFolder(folder);
					}

					return ChunkedUploadResult.Fail(ChunkedUploadStatus.TooLarge,
						allowed < maxChunkBytes ? "file too large" : "chunk too large");
				}
			}

			File.Move(writingPath, partPath, true);
			return null;
		}
		catch ( Exception ex ) when ( ex is IOException or DirectoryNotFoundException )
		{
			// the same chunk is being written by a retry, or the folder is already merging:
			// the client can safely resend
			return new ChunkedUploadResult
			{
				Status = ChunkedUploadStatus.Incomplete,
				Total = chunk.Total
			};
		}
	}

	/// <summary>
	///     What the merged file must look like; grouped to keep the parameter list short
	/// </summary>
	internal sealed record MergeExpectation(string FileName, long? FileSize, string Sha256);

	internal static async Task<ChunkedUploadResult> MergeAsync(AppSettings appSettings,
		string folder, int total, MergeExpectation expectation,
		CancellationToken cancellationToken, long maxTotalBytes = MaxTotalBytes)
	{
		var fileName = expectation.FileName;
		var expectedFileSize = expectation.FileSize;
		var expectedSha256 = expectation.Sha256;
		// Only one concurrent request can win this rename, the others see Incomplete
		var mergingFolder = folder + "_merging";
		try
		{
			Directory.Move(folder, mergingFolder);
		}
		catch ( Exception ex ) when ( ex is IOException or DirectoryNotFoundException )
		{
			return new ChunkedUploadResult { Status = ChunkedUploadStatus.Incomplete, Total = total };
		}

		var outputFolder = Path.Combine(appSettings.TempFolder,
			"stream_" + Base32.Encode(FileHash.GenerateRandomBytes(4)));
		var outputPath = Path.Combine(outputFolder, SafeFileName(fileName));
		var success = false;

		try
		{
			var indexes = StoredPartIndexes(mergingFolder).Where(i => i < total).ToList();
			var parts = indexes.Select(i => Path.Combine(mergingFolder, $"{i:D6}.part")).ToList();
			if ( indexes.Count != total )
			{
				// total changed during upload or a chunk is missing: let the client restart
				return ChunkedUploadResult.Fail(ChunkedUploadStatus.Corrupt,
					"chunks do not match the total");
			}

			Directory.CreateDirectory(outputFolder);
			using var hash = SHA256.Create();
			long written = 0;
			await using ( var output = new FileStream(outputPath, FileMode.Create,
							 FileAccess.Write, FileShare.None, 81920, true) )
			{
				foreach ( var part in parts )
				{
					await using var input = new FileStream(part, FileMode.Open,
						FileAccess.Read, FileShare.Read, 81920, true);
					var buffer = new byte[81920];
					int read;
					while ( ( read = await input.ReadAsync(buffer, cancellationToken) ) > 0 )
					{
						written += read;
						if ( written > maxTotalBytes )
						{
							throw new InvalidDataException("merged file too large");
						}

						hash.TransformBlock(buffer, 0, read, null, 0);
						await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
					}
				}
			}

			hash.TransformFinalBlock([], 0, 0);

			if ( expectedFileSize != null && expectedFileSize != written )
			{
				CleanupFolder(outputFolder);
				return ChunkedUploadResult.Fail(ChunkedUploadStatus.Corrupt,
					"file size does not match");
			}

			if ( !string.Equals(Convert.ToHexString(hash.Hash!), expectedSha256.Trim(),
					 StringComparison.OrdinalIgnoreCase) )
			{
				CleanupFolder(outputFolder);
				return ChunkedUploadResult.Fail(ChunkedUploadStatus.Corrupt,
					"checksum does not match");
			}

			success = true;
			return new ChunkedUploadResult
			{
				Status = ChunkedUploadStatus.Complete,
				Received = total,
				Total = total,
				MergedFilePath = outputPath
			};
		}
		catch ( InvalidDataException )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.TooLarge, "file too large");
		}
		finally
		{
			CleanupFolder(mergingFolder);
			if ( !success )
			{
				// also on cancel or IO errors, a merged file can be huge
				CleanupFolder(outputFolder);
			}
		}
	}

	/// <summary>
	///     Copy at most maxBytes; false when the source has more
	/// </summary>
	internal static async Task<bool> CopyLimitedAsync(Stream source, Stream destination,
		long maxBytes, CancellationToken cancellationToken)
	{
		var buffer = new byte[81920];
		long total = 0;
		int read;
		while ( ( read = await source.ReadAsync(buffer, cancellationToken) ) > 0 )
		{
			total += read;
			if ( total > maxBytes )
			{
				return false;
			}

			await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
		}

		return true;
	}

	private static readonly Regex WindowsDeviceNameRegex = new(
		@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])\z",
		RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));

	internal static bool IsWindowsDeviceName(string nameWithoutExtension)
	{
		return WindowsDeviceNameRegex.IsMatch(nameWithoutExtension);
	}

	internal static string SafeFileName(string? fileName)
	{
		var name = Path.GetFileName(fileName ?? string.Empty);
		var slug = GenerateSlugHelper.GenerateSlug(Path.GetFileNameWithoutExtension(name),
			true, false, true);
		if ( string.IsNullOrEmpty(slug) )
		{
			slug = Base32.Encode(FileHash.GenerateRandomBytes(8));
		}

		if ( IsWindowsDeviceName(slug) )
		{
			// 'con.jpg' or 'nul.jpg' open a device instead of a file on Windows
			slug += "_file";
		}

		var extension = Path.GetExtension(name);
		var validExtension = extension.Length is > 1 and < 16 &&
							 extension.Skip(1).All(char.IsAsciiLetterOrDigit);
		return slug + ( validExtension ? extension : ".unknown" );
	}

	internal static void RemoveStaleChunkFolders(AppSettings appSettings)
	{
		try
		{
			foreach ( var dir in Directory.GetDirectories(appSettings.TempFolder, "chunks_*") )
			{
				if ( DateTime.UtcNow - Directory.GetLastWriteTimeUtc(dir) > StaleAfter )
				{
					CleanupFolder(dir);
				}
			}
		}
		catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
		{
			// best effort only
		}
	}

	internal static void CleanupFolder(string folder)
	{
		try
		{
			if ( Directory.Exists(folder) )
			{
				Directory.Delete(folder, true);
			}
		}
		catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
		{
			// best effort only
		}
	}
}

public enum ChunkedUploadStatus
{
	Incomplete,
	Complete,
	BadRequest,
	TooLarge,
	Corrupt,
	TooManyUploads
}

public sealed class ChunkedUploadResult
{
	public ChunkedUploadStatus Status { get; init; }
	public int Received { get; init; }
	public int Total { get; init; }
	public string? Message { get; init; }

	/// <summary>
	///     Only set when Status is Complete; the merged file in the temp folder
	/// </summary>
	public string? MergedFilePath { get; init; }

	internal static ChunkedUploadResult Fail(ChunkedUploadStatus status, string message)
	{
		return new ChunkedUploadResult { Status = status, Message = message };
	}
}

/// <summary>
///     The headers of one chunk request
/// </summary>
public sealed class ChunkInfo
{
	public string UploadId { get; init; } = string.Empty;
	public int Index { get; init; }
	public int Total { get; init; }
	public string FileName { get; init; } = string.Empty;
	public long? ExpectedFileSize { get; init; }
	public string? ExpectedSha256 { get; init; }

	/// <summary>
	///     The user, scopes the upload id
	/// </summary>
	public string Owner { get; init; } = string.Empty;

	/// <summary>
	///     The 'to' path, scopes the upload id
	/// </summary>
	public string Destination { get; init; } = string.Empty;
}
