using System;
using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using starsky.foundation.storage.Storage;
using starskytest.FakeMocks;

namespace starskytest.FakeCreateAn.CreateFakeExifToolWindows;

public class CreateFakeExifToolWindows
{
	public readonly ImmutableArray<byte> Bytes = [.. Array.Empty<byte>()];

	public readonly string ExifToolPath = string.Empty;

	public CreateFakeExifToolWindows()
	{
		var dirName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if ( string.IsNullOrEmpty(dirName) )
		{
			return;
		}

		var path = Path.Combine(dirName, "FakeCreateAn",
			"CreateFakeExifToolWindows", "exiftool(-k).exe");

		ExifToolPath = path;
		Bytes = [.. StreamToBytes(path)];
	}

	private static byte[] StreamToBytes(string path)
	{
		var input = new StorageHostFullPathFilesystem(new FakeIWebLogger()).ReadStream(path);
		using var ms = new MemoryStream();
		input.CopyTo(ms);
		input.Dispose();
		return ms.ToArray();
	}
}
