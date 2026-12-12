using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.rawdecode;
using starsky.foundation.rawdecode.Decoders;
using starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class RafTest
{
	private static ushort[] Samples(int count, int maxValue)
	{
		var samples = new ushort[count];
		for ( var i = 0; i < count; i++ )
		{
			samples[i] = ( ushort ) ( ( i * 977 ) % maxValue );
		}

		return samples;
	}

	[TestMethod]
	public void Raf_Words16_RoundTrips()
	{
		var samples = Samples(8 * 4, 16384);
		var file = SyntheticRaf.Create(8, 4, 14, SyntheticRaf.Words(samples), "X70");
		Assert.IsTrue(RafDecoder.IsRaf(file));

		var raw = RawDecoder.Decode(file);
		Assert.AreEqual("FUJIFILM", raw.Make);
		Assert.AreEqual("X70", raw.Model);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(16383, raw.WhiteLevel);
		Assert.AreEqual(100, raw.BlackLevel[0]);
		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 }, raw.CfaPattern);
	}

	[TestMethod]
	public void Raf_Packed12_RoundTrips()
	{
		var samples = Samples(8 * 4, 4096);
		var file = SyntheticRaf.Create(8, 4, 12, SyntheticRaf.Packed12(samples), "X-A2");
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(4095, raw.WhiteLevel);
	}

	[TestMethod]
	public void Raf_XTrans_LayoutIsReversedAndShiftedByCrop()
	{
		const int size = 12;
		var samples = Samples(size * size, 16384);
		// stored layout: first row G R B G B R, then 5 rows of a distinguishable colour sequence
		var layout = new byte[36];
		for ( var i = 0; i < 36; i++ )
		{
			layout[i] = ( byte ) ( ( i * 7 % 36 ) % 3 );
		}

		var file = SyntheticRaf.Create(size, size, 14, SyntheticRaf.Words(samples), "X-T3",
			layout, [1, 2, 6, 6]);
		var raw = RawDecoder.Decode(file);

		Assert.AreEqual(6, raw.Width);
		Assert.AreEqual(6, raw.Height);
		Assert.HasCount(36, raw.CfaPattern);
		// cropped sample (0,0) is source sample (x 2, y 1)
		Assert.AreEqual(samples[( 1 * size ) + 2], raw.Mosaic[0]);
		Assert.AreEqual(samples[( 6 * size ) + 7], raw.Mosaic[( 5 * 6 ) + 5]);
		// pattern cell for source (x 2, y 1) in the reversed layout
		var reversed = new byte[36];
		for ( var i = 0; i < 36; i++ )
		{
			reversed[35 - i] = layout[i];
		}

		Assert.AreEqual(reversed[( 1 * 6 ) + 2], raw.CfaPattern[0]);
		Assert.AreEqual(reversed[( ( 1 + 3 ) % 6 * 6 ) + ( ( 2 + 4 ) % 6 )], raw.CfaPattern[( 3 * 6 ) + 4]);
	}

	[TestMethod]
	public void Raf_ReadsWhiteBalanceAsGreenRedBlue()
	{
		var file = SyntheticRaf.Create(8, 4, 14, SyntheticRaf.Words(Samples(32, 16384)), "X70",
			grb: [300, 600, 500]);
		var raw = RawDecoder.Decode(file);
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(0.5, raw.AsShotNeutral[0], 1e-9);
		Assert.AreEqual(1.0, raw.AsShotNeutral[1], 1e-9);
		Assert.AreEqual(0.6, raw.AsShotNeutral[2], 1e-9);
	}

	[TestMethod]
	public void Raf_AsShotWhiteBalance_WinsOverTheAutomaticOne()
	{
		var file = SyntheticRaf.Create(8, 4, 14, SyntheticRaf.Words(Samples(32, 16384)), "X70",
			grb: [300, 600, 500], asShotGrb: [300, 400, 300]);
		var raw = RawDecoder.Decode(file);
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(0.75, raw.AsShotNeutral[0], 1e-9);
		Assert.AreEqual(1.0, raw.AsShotNeutral[2], 1e-9);
	}

	[TestMethod]
	public void Raf_UnknownPixelFormat_IsNotSupported()
	{
		// neither uncompressed nor the Fuji compression signature
		var file = SyntheticRaf.Create(8, 4, 14, new byte[40], "X-H2S");
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(file));
	}

	[TestMethod]
	public void Raf_WithoutDescriptionBlock_IsNotSupported()
	{
		var file = SyntheticRaf.Create(8, 4, 14, new byte[64], "FinePix E900", withMeta: false);
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(file));
	}

	[TestMethod]
	public void Raf_NotRaf_IsRejected()
	{
		Assert.IsFalse(RafDecoder.IsRaf(new byte[400]));
	}

	[TestMethod]
	public void Render_XTrans_FlatFieldStaysGrey()
	{
		const int size = 24;
		var layout = new byte[]
		{
			1, 0, 2, 1, 2, 0, 2, 1, 1, 0, 1, 1, 0, 1, 1, 2, 1, 1,
			1, 2, 0, 1, 0, 2, 0, 1, 1, 2, 1, 1, 2, 1, 1, 0, 1, 1
		};
		var samples = new ushort[size * size];
		Array.Fill(samples, ( ushort ) 8000);
		var file = SyntheticRaf.Create(size, size, 14, SyntheticRaf.Words(samples), "X-T3", layout);
		var image = RawRenderer.Render(RawDecoder.Decode(file));

		// every output pixel needs all three colours interpolated, also at the borders
		for ( var i = 0; i + 2 < image.Pixels.Length; i += 3 )
		{
			Assert.IsLessThanOrEqualTo(2, Math.Abs(image.Pixels[i] - image.Pixels[i + 1]));
			Assert.IsLessThanOrEqualTo(2, Math.Abs(image.Pixels[i + 2] - image.Pixels[i + 1]));
			Assert.IsGreaterThan(0, image.Pixels[i + 1]);
		}
	}

	[TestMethod]
	public void CfaLayout_PeriodDependsOnPatternSize()
	{
		Assert.AreEqual(2, CfaLayout.Period(new byte[4]));
		Assert.AreEqual(6, CfaLayout.Period(new byte[36]));
		Assert.AreEqual(( 1 * 6 ) + 2, CfaLayout.Cell(6, 8, 7));
	}

	[TestMethod]
	public void CameraProfiles_Fujifilm_HasBrandMatrix()
	{
		Assert.IsNotNull(CameraProfiles.Find("FUJIFILM", "X-T3"));
	}
}
