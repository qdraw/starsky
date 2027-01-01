using System;
using System.Collections.Immutable;
using System.IO;
using System.Reflection;

namespace starskytest.FakeCreateAn.CreateAnImageAvif;

/// <summary>
///     64 x 48 pixel still image
/// </summary>
public class CreateAnImageAvif
{
	public readonly ImmutableArray<byte> Bytes = [.. Array.Empty<byte>()];

	public CreateAnImageAvif()
	{
		var dirName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if ( string.IsNullOrEmpty(dirName) )
		{
			return;
		}

		Bytes =
		[
			.. File.ReadAllBytes(Path.Combine(dirName, "FakeCreateAn",
				"CreateAnImageAvif", "test.avif"))
		];
	}
}
