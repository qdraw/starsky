using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Codecs;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Lossless JPEG decoder: broken scan headers</summary>
[TestClass]
public sealed class LosslessJpegDecoderTest
{
	/// <summary>
	///     SOF3 with <paramref name="sampling" /> per component and a one symbol Huffman table
	///     (code 0000 = category 0)
	/// </summary>
	internal static byte[] ZeroScanJpeg(int width, byte[] sampling, int precision, int tableSelect = 0)
	{
		var n = sampling.Length;
		using var ms = new MemoryStream();
		ms.Write([0xFF, 0xD8]);
		var counts = new byte[16];
		counts[3] = 1;
		ms.Write([0xFF, 0xC4, 0, 2 + 1 + 16 + 1, 0x00]);
		ms.Write(counts);
		ms.WriteByte(0);
		ms.Write([0xFF, 0xC3, 0, ( byte ) ( 8 + ( 3 * n ) ), ( byte ) precision, 0, 1,
			( byte ) ( width >> 8 ), ( byte ) width, ( byte ) n]);
		for ( var c = 0; c < n; c++ )
		{
			ms.Write([( byte ) ( c + 1 ), sampling[c], 0]);
		}

		ms.Write([0xFF, 0xDA, 0, ( byte ) ( 6 + ( 2 * n ) ), ( byte ) n]);
		for ( var c = 0; c < n; c++ )
		{
			ms.Write([( byte ) ( c + 1 ), ( byte ) ( tableSelect << 4 )]);
		}

		ms.Write([1, 0, 0]);
		ms.Write(new byte[64]);
		ms.Write([0xFF, 0xD9]);
		return ms.ToArray();
	}

	[TestMethod]
	public void LosslessJpeg_TableSelectorAboveThree_IsInvalid()
	{
		var jpeg = ZeroScanJpeg(4, [0x11], 12, 5);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			LosslessJpegDecoder.Decode(jpeg, 0, jpeg.Length));
	}
}
