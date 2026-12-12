using System;
using System.Collections.Generic;

namespace starsky.foundation.heifdecode.Container;

/// <summary>
///     Reads only the orientation tag (0x0112) from the Exif item of a HEIF file. Nothing else of
///     the Exif block is needed here; metadata is read elsewhere in Starsky.
/// </summary>
internal static class ExifOrientation
{
	private const ushort OrientationTag = 0x0112;

	/// <param name="item">The item data: a 4 byte offset to the TIFF header, then the Exif data</param>
	/// <returns>1 to 8, or null when absent or malformed (never throws: broken Exif is not a reason to fail a decode)</returns>
	public static int? Parse(byte[] item)
	{
		var ifd = LocateFirstIfd(item, out var littleEndian);
		if ( ifd < 0 )
		{
			return null;
		}

		var count = ( int ) ReadUInt(item, ifd, 2, littleEndian);
		for ( var i = 0; i < count && ifd + 2 + ( ( i + 1 ) * 12 ) <= item.Length; i++ )
		{
			var entry = ifd + 2 + ( i * 12 );
			if ( ReadUInt(item, entry, 2, littleEndian) != OrientationTag )
			{
				continue;
			}

			var value = ( int ) ReadUInt(item, entry + 8, 2, littleEndian);
			return value is >= 1 and <= 8 ? value : null;
		}

		return null;
	}

	/// <returns>The position of IFD0 in the item, or -1 when the TIFF header is missing or points outside</returns>
	private static int LocateFirstIfd(byte[] item, out bool littleEndian)
	{
		littleEndian = false;
		if ( item.Length < 4 )
		{
			return -1;
		}

		var tiff = 4 + ( int ) Math.Min(ReadUInt(item, 0, 4, false), int.MaxValue - 4);
		if ( tiff + 8 > item.Length )
		{
			return -1;
		}

		littleEndian = item[tiff] == 'I' && item[tiff + 1] == 'I';
		if ( !littleEndian && !( item[tiff] == 'M' && item[tiff + 1] == 'M' ) )
		{
			return -1;
		}

		var ifd = tiff + ( int ) Math.Min(ReadUInt(item, tiff + 4, 4, littleEndian), int.MaxValue - tiff);
		return ifd + 2 > item.Length ? -1 : ifd;
	}

	/// <summary>
	///     The same orientation as irot/imir properties, in the order they are applied: the mirror
	///     comes first, then the rotation (counter clockwise quarter turns).
	/// </summary>
	public static List<HeifProperty> ToTransforms(int orientation)
	{
		var transforms = new List<HeifProperty>();
		if ( orientation is 2 or 5 or 7 )
		{
			transforms.Add(new ImageMirror(0));
		}

		if ( orientation == 4 )
		{
			transforms.Add(new ImageMirror(1));
		}

		var turns = orientation switch { 3 => 2, 5 or 8 => 1, 6 or 7 => 3, _ => 0 };
		if ( turns != 0 )
		{
			transforms.Add(new ImageRotation(turns));
		}

		return transforms;
	}

	private static long ReadUInt(byte[] data, int offset, int size, bool littleEndian)
	{
		long value = 0;
		for ( var i = 0; i < size; i++ )
		{
			var b = data[offset + ( littleEndian ? size - 1 - i : i )];
			value = ( value << 8 ) | b;
		}

		return value;
	}
}
