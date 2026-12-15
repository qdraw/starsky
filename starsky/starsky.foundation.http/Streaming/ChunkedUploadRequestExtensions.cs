using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using starsky.foundation.platform.Models;

namespace starsky.foundation.http.Streaming;

public static class ChunkedUploadRequestExtensions
{
	/// <summary>
	///     Reads the chunk headers and stores the body as a chunk.
	///     Headers: upload-id, chunk-index (0-based), chunk-total, filename,
	///     file-sha256 (required on the last chunk), optional: file-size.
	///     The owner (user) and destination scope the upload id.
	/// </summary>
	public static async Task<ChunkedUploadResult> AddChunkAsync(this HttpRequest request,
		AppSettings appSettings, string owner, string destination,
		CancellationToken cancellationToken = default)
	{
		if ( !int.TryParse(request.Headers["chunk-index"], NumberStyles.None,
				 CultureInfo.InvariantCulture, out var index) ||
			 !int.TryParse(request.Headers["chunk-total"], NumberStyles.None,
				 CultureInfo.InvariantCulture, out var total) )
		{
			return ChunkedUploadResult.Fail(ChunkedUploadStatus.BadRequest,
				"missing or invalid 'chunk-index' or 'chunk-total' header");
		}

		long? fileSize = null;
		var fileSizeHeader = request.Headers["file-size"].ToString();
		if ( !string.IsNullOrEmpty(fileSizeHeader) )
		{
			if ( !long.TryParse(fileSizeHeader, NumberStyles.None,
					CultureInfo.InvariantCulture, out var parsedSize) )
			{
				return ChunkedUploadResult.Fail(ChunkedUploadStatus.BadRequest,
					"invalid 'file-size' header");
			}

			fileSize = parsedSize;
		}

		var chunk = new ChunkInfo
		{
			UploadId = request.Headers["upload-id"].ToString(),
			Index = index,
			Total = total,
			FileName = FileStreamingHelper.HeaderFileName(request),
			ExpectedFileSize = fileSize,
			ExpectedSha256 = request.Headers["file-sha256"].ToString(),
			Owner = owner,
			Destination = destination
		};
		return await ChunkedUploadHelper.AddChunkAsync(appSettings, request.Body, chunk,
			cancellationToken);
	}
}
