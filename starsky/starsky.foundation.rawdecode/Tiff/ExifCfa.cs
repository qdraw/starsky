using System.IO;

namespace starsky.foundation.rawdecode.Tiff;

internal static class ExifCfa
{
	private const ushort TagExifIfd = 34665;
	private const ushort TagCfaPattern = 41730;

	/// <summary>
	///     The 2x2 pattern from the Exif CFAPattern tag (two 16 bit dimensions, then one byte per
	///     cell with 0 = red, 1 = green, 2 = blue), or null when the file has none.
	/// </summary>
	public static byte[]? Read(TiffReader tiff, TiffIfd ifd0)
	{
		if ( !ifd0.Entries.TryGetValue(TagExifIfd, out var exifEntry) )
		{
			return null;
		}

		var exif = tiff.ReadIfdAt(tiff.U32(exifEntry.DataOffset));
		if ( !exif.Entries.TryGetValue(TagCfaPattern, out var e) || e.Count < 8 ||
			 tiff.U16(e.DataOffset) != 2 || tiff.U16(e.DataOffset + 2) != 2 )
		{
			return null;
		}

		var values = tiff.ReadUInts(e with { Type = 1 });
		var pattern = new byte[4];
		for ( var i = 0; i < 4; i++ )
		{
			if ( values[4 + i] > 2 )
			{
				throw new InvalidDataException("Unknown CFA colour");
			}

			pattern[i] = ( byte ) values[4 + i];
		}

		return pattern;
	}
}
