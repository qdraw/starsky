using Microsoft.AspNetCore.Mvc;
using starsky.foundation.http.Streaming;

namespace starsky.Helpers;

public static class ChunkedUploadResponse
{
	/// <summary>
	///     Map a not-complete result to a http response
	/// </summary>
	public static IActionResult ToActionResult(ControllerBase controller,
		ChunkedUploadResult result)
	{
		return result.Status switch
		{
			ChunkedUploadStatus.Incomplete => controller.StatusCode(202, result),
			ChunkedUploadStatus.TooLarge => controller.StatusCode(413, result.Message),
			ChunkedUploadStatus.TooManyUploads => controller.StatusCode(429, result.Message),
			ChunkedUploadStatus.Corrupt => controller.StatusCode(422, result.Message),
			_ => controller.BadRequest(result.Message)
		};
	}
}
