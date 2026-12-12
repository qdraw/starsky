using System.IO;

namespace starsky.foundation.rawdecode;

/// <summary>
///     Size limits for untrusted files: dimensions come from the file itself, so they are
///     checked before any array is allocated from them.
/// </summary>
internal static class RawLimits
{
	/// <summary>134 MP; the largest supported cameras are about 100 MP</summary>
	internal const long MaxPixels = 1L << 27;

	/// <summary>Linear (3 samples per pixel) images of the maximum size</summary>
	internal const long MaxSamples = 3 * MaxPixels;

	// Deflate is the densest codec used (at most 1032:1); the others are far less dense
	private const long MaxSamplesPerByte = 1032;

	/// <exception cref="InvalidDataException">Not a plausible image size</exception>
	internal static void CheckImage(long width, long height, long samplesPerPixel,
		long dataLength)
	{
		if ( width <= 0 || height <= 0 || width * height > MaxPixels ||
		     width * height * samplesPerPixel > MaxSamples )
		{
			throw new InvalidDataException("Implausible raw dimensions");
		}

		// A few bytes can not hold a large image: refuse before allocating for it
		if ( width * height * samplesPerPixel > ( dataLength + 1024 ) * MaxSamplesPerByte )
		{
			throw new InvalidDataException("The file is too small for its dimensions");
		}
	}
}
