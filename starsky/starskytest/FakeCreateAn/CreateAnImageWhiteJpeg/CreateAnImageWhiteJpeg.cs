using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using starsky.foundation.storage.Storage;
using starskytest.FakeMocks;

namespace starskytest.FakeCreateAn.CreateAnImageWhiteJpeg;

public class CreateAnImageWhiteJpeg
{
	public readonly ImmutableArray<byte> Bytes = [];

	public CreateAnImageWhiteJpeg()
	{
		var dirName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if ( string.IsNullOrEmpty(dirName) )
		{
			return;
		}

		var path = Path.Combine(dirName, "FakeCreateAn",
			"CreateAnImageWhiteJpeg", "white.jpg");

		FullFilePath = path;
		Bytes = [.. StreamToBytes(path)];
	}

	public string FullFilePath { get; set; } = string.Empty;

	private static byte[] StreamToBytes(string path)
	{
		var input = new StorageHostFullPathFilesystem(new FakeIWebLogger()).ReadStream(path);
		using var ms = new MemoryStream();
		input.CopyTo(ms);
		input.Dispose();
		return ms.ToArray();
	}
}
