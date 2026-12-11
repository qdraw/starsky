using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.rawdecode;
using starsky.foundation.rawdecode.Decoders;
using starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class NefTest
{
	private static ushort[] Gradient(int width, int height)
	{
		var samples = new ushort[width * height];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				// Sharp jumps force long and short codes, negative and positive differences
				samples[( y * width ) + x] = (ushort) ( ( ( x * 311 ) + ( y * 1237 ) + ( x * y * 17 ) ) %
														4096 );
			}
		}

		return samples;
	}

	[TestMethod]
	public void Nef_Uncompressed12_RoundTrips()
	{
		var samples = Gradient(8, 4);
		var file = SyntheticNef.Create(8, 4, 12, 1, SyntheticNef.Pack12(samples), "NIKON CORPORATION",
			"NIKON D2Hs", null);
		Assert.IsTrue(NefDecoder.IsNef(file));

		var raw = RawDecoder.Decode(file);
		Assert.AreEqual("NIKON D2Hs", raw.Model);
		Assert.AreEqual(8, raw.Width);
		Assert.AreEqual(4, raw.Height);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(4095, raw.WhiteLevel);
	}

	[TestMethod]
	public void Nef_Packed12InCompressedContainer_RoundTrips()
	{
		// Coolpix NRW: compression 34713 but plain packed rows and no linearization table
		var samples = Gradient(16, 4);
		var file = SyntheticNef.Create(16, 4, 12, 34713, SyntheticNef.Pack12(samples), "NIKON",
			"COOLPIX P340", null);
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		// no black level of its own: the model default applies
		Assert.AreEqual(200, raw.BlackLevel[0]);
	}

	[TestMethod]
	public void Nef_Lossless12_RoundTrips()
	{
		var vpred = new ushort[] { 100, 200, 300, 400 };
		var samples = Gradient(12, 6);
		var strip = SyntheticNef.EncodeLossless12(samples, 12, 6, vpred);
		var file = SyntheticNef.Create(12, 6, 12, 34713, strip, "NIKON CORPORATION", "NIKON D850",
			[SyntheticNef.LosslessLinearization(vpred)]);

		var raw = RawDecoder.Decode(file);
		Assert.AreEqual(12, raw.Width);
		Assert.AreEqual(6, raw.Height);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(4095, raw.WhiteLevel);
	}

	[TestMethod]
	public void Nef_ReadsWhiteBalanceAndBlackLevelFromMakerNote()
	{
		var vpred = new ushort[] { 0, 0, 0, 0 };
		var samples = Gradient(4, 4);
		var strip = SyntheticNef.EncodeLossless12(samples, 4, 4, vpred);
		var file = SyntheticNef.Create(4, 4, 12, 34713, strip, "NIKON CORPORATION", "NIKON D850",
		[
			SyntheticNef.LosslessLinearization(vpred),
			SyntheticNef.Rationals(0x0c, ( 512, 256 ), ( 384, 256 ), ( 256, 256 ), ( 256, 256 )),
			// 14 bit units: 12 bit data has a quarter of that
			SyntheticNef.Short(0x3d, 400, 400, 400, 400)
		]);

		var raw = RawDecoder.Decode(file);
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(0.5, raw.AsShotNeutral[0], 1e-9);
		Assert.AreEqual(1.0, raw.AsShotNeutral[1], 1e-9);
		Assert.AreEqual(1 / 1.5, raw.AsShotNeutral[2], 1e-9);
		Assert.AreEqual(100, raw.BlackLevel[0]);
	}

	[TestMethod]
	public void Nef_TruncatedHuffmanData_Throws()
	{
		var vpred = new ushort[] { 0, 0, 0, 0 };
		var samples = Gradient(64, 64);
		var strip = SyntheticNef.EncodeLossless12(samples, 64, 64, vpred);
		Array.Resize(ref strip, strip.Length / 4);
		var file = SyntheticNef.Create(64, 64, 12, 34713, strip, "NIKON CORPORATION", "NIKON D850",
			[SyntheticNef.LosslessLinearization(vpred)]);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(file));
	}

	[TestMethod]
	public void Nef_WithoutLinearizationTable_IsNotSupported()
	{
		// High Efficiency (TicoRAW) files carry no Huffman table and are smaller than packed data
		var file = SyntheticNef.Create(64, 64, 14, 34713, new byte[512], "NIKON CORPORATION",
			"NIKON Z6_3", []);
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(file));
	}

	[TestMethod]
	public void Nef_OtherBrand_IsNotNef()
	{
		var file = SyntheticNef.Create(8, 4, 12, 1, SyntheticNef.Pack12(Gradient(8, 4)), "Canon",
			"Canon EOS", null);
		Assert.IsFalse(NefDecoder.IsNef(file));
	}

	[TestMethod]
	[DataRow("NIKON CORPORATION", "NIKON D850", "nikon|nikond850")]
	[DataRow("NIKON", "COOLPIX P340", "nikon|coolpixp340")]
	public void CameraProfiles_Key_TreatsNikonMakeVariantsAlike(string make, string model,
		string expected)
	{
		Assert.AreEqual(expected, CameraProfiles.Key(make, model));
	}

	[TestMethod]
	public void CameraProfiles_UnknownNikon_FallsBackToBrandMatrix()
	{
		var matrix = CameraProfiles.Find("NIKON CORPORATION", "NIKON Z 9000");
		Assert.IsNotNull(matrix);
		Assert.HasCount(9, matrix);
		Assert.AreSequenceEqual(matrix, CameraProfiles.Find("NIKON", "COOLPIX UNKNOWN")!);
	}

	[TestMethod]
	public void Nef_Render_DoesNotThrow()
	{
		var vpred = new ushort[] { 100, 200, 300, 400 };
		var samples = Gradient(12, 6);
		var file = SyntheticNef.Create(12, 6, 12, 34713,
			SyntheticNef.EncodeLossless12(samples, 12, 6, vpred), "NIKON CORPORATION", "NIKON D850",
			[SyntheticNef.LosslessLinearization(vpred)]);
		var image = RawRenderer.Render(RawDecoder.Decode(file));
		Assert.AreEqual(12, image.Width);
		Assert.AreEqual(6, image.Height);
	}
}
