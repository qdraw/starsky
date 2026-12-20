using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.http.Streaming;
using starsky.Helpers;

namespace starskytest.Helpers;

[TestClass]
public sealed class ChunkedUploadResponseTest
{
	[TestMethod]
	[DataRow(ChunkedUploadStatus.Incomplete, 202)]
	[DataRow(ChunkedUploadStatus.TooLarge, 413)]
	[DataRow(ChunkedUploadStatus.TooManyUploads, 429)]
	[DataRow(ChunkedUploadStatus.Corrupt, 422)]
	[DataRow(ChunkedUploadStatus.BadRequest, 400)]
	[DataRow(ChunkedUploadStatus.Complete, 400)]
	[DataRow(( ChunkedUploadStatus ) 99, 400)]
	public void ToActionResult_MapsStatus(ChunkedUploadStatus status, int expected)
	{
		var result = ChunkedUploadResponse.ToActionResult(new TestController(),
			new ChunkedUploadResult { Status = status, Message = "message" });

		Assert.AreEqual(expected, ( result as ObjectResult )?.StatusCode);
	}

	private sealed class TestController : ControllerBase;
}
