using System;
using starsky.foundation.rawdecode.Decoders;
using starsky.foundation.rawdecode.Models;

namespace starsky.foundation.rawdecode;

/// <summary>
///     Decodes sensor data of RAW files without any external library or embedded preview.
///     Currently: DNG (CFA, uncompressed / lossless JPEG / deflate).
/// </summary>
public static class RawDecoder
{
	/// <exception cref="NotSupportedException">Format or variant is not supported (yet)</exception>
	/// <exception cref="System.IO.InvalidDataException">File is corrupt or truncated</exception>
	public static RawImage Decode(byte[] data)
	{
		if ( DngDecoder.IsDng(data) )
		{
			return DngDecoder.Decode(data);
		}

		throw new NotSupportedException("Unsupported RAW format");
	}
}
