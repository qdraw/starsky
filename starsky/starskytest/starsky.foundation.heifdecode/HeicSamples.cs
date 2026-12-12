using System;
using System.IO;
using System.Linq;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>Real files for the tests that need STARSKY_HEIC_SAMPLES</summary>
internal static class HeicSamples
{
	/// <summary>False for files that use tools the decoder deliberately lacks (e.g. 4:2:2), so a folder can mix them</summary>
	public static bool IsSupported(string file)
	{
		try
		{
			var container = HeifContainer.Parse(File.ReadAllBytes(file));
			var node = container.ResolvePrimaryImage();
			while ( node is GridImageNode grid )
			{
				node = grid.Tiles[0];
			}

			HevcPicture.Parse(( CodedImageNode ) node);
			return true;
		}
		catch ( NotSupportedException )
		{
			return false;
		}
	}

	public static bool IsHeic(string file) =>
		file.EndsWith(".heic", StringComparison.OrdinalIgnoreCase) ||
		file.EndsWith(".heif", StringComparison.OrdinalIgnoreCase);

	public static string[] Supported(string folder) =>
		[.. Directory.EnumerateFiles(folder).Where(IsHeic).Where(IsSupported).OrderBy(f => f)];
}
