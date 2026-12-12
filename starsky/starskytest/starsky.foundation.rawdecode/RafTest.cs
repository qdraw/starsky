using System.Collections.Generic;
using System.IO;
using System.Text;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Decoders;
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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

	private static byte[] Raf(int width = 16, int height = 8, int bits = 14, byte[]? layout = null,
		int[]? crop = null)
	{
		var samples = new ushort[width * height];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( 1000 + i );
		}

		return SyntheticRaf.Create(width, height, bits, SyntheticRaf.Words(samples), "X-T5", layout,
			crop);
	}

	private static void PutBe(byte[] file, int offset, uint value)
	{
		file[offset] = ( byte ) ( value >> 24 );
		file[offset + 1] = ( byte ) ( value >> 16 );
		file[offset + 2] = ( byte ) ( value >> 8 );
		file[offset + 3] = ( byte ) value;
	}

	[TestMethod]
	public void Raf_NotRaf_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => RafDecoder.Decode(new byte[300]));
	}

	[TestMethod]
	[DataRow(0, 8, 14)]
	[DataRow(16, 0, 14)]
	[DataRow(16, 8, 10)]
	public void Raf_ImplausibleDescription_Throws(int width, int height, int bits)
	{
		var file = Raf(width == 0 ? 16 : width, height == 0 ? 8 : height, bits);
		// overwrite the values in the description instead of the layout
		var meta = ( int ) ( ( file[100] << 24 ) | ( file[101] << 16 ) | ( file[102] << 8 ) | file[103] );
		if ( width == 0 )
		{
			PatchMeta(file, meta, 0xf001, 0);
		}

		if ( height == 0 )
		{
			PatchMeta(file, meta, 0xf002, 0);
		}

		Assert.ThrowsExactly<InvalidDataException>(() => RafDecoder.Decode(file));
	}

	/// <summary>Sets the value of a LONG entry in the little endian description block</summary>
	private static void PatchMeta(byte[] file, int meta, ushort tag, uint value)
	{
		for ( var i = meta + 28; i < meta + 200; i += 12 )
		{
			if ( file[i] == ( byte ) tag && file[i + 1] == tag >> 8 )
			{
				BitConverter.GetBytes(value).CopyTo(file, i + 8);
				return;
			}
		}

		throw new InvalidOperationException("entry not found");
	}

	[TestMethod]
	public void Raf_PixelsBeyondTheFile_Throw()
	{
		var file = Raf();
		Array.Resize(ref file, file.Length - 20);
		Assert.ThrowsExactly<InvalidDataException>(() => RafDecoder.Decode(file));
	}

	[TestMethod]
	public void Raf_DescriptionWithoutRawEntry_Throws()
	{
		var file = Raf();
		var meta = ( int ) ( ( file[100] << 24 ) | ( file[101] << 16 ) | ( file[102] << 8 ) | file[103] );
		file[meta + 10] = 0x01; // tag 0xf000 becomes 0xf001 in the first IFD
		Assert.ThrowsExactly<InvalidDataException>(() => RafDecoder.Decode(file));
	}

	[TestMethod]
	public void Raf_WithoutBlackLevel_UsesZero()
	{
		var file = Raf();
		var meta = ( int ) ( ( file[100] << 24 ) | ( file[101] << 16 ) | ( file[102] << 8 ) | file[103] );
		for ( var i = meta + 28; i < meta + 200; i += 12 )
		{
			if ( file[i] == 0x0a && file[i + 1] == 0xf0 )
			{
				file[i + 4] = 0; // no values
			}
		}

		Assert.AreEqual(0, RafDecoder.Decode(file).BlackLevel[0]);
	}

	[TestMethod]
	public void Raf_BadXTransLayout_Throws()
	{
		var layout = new byte[36];
		layout[5] = 7;
		Assert.ThrowsExactly<InvalidDataException>(() => RafDecoder.Decode(Raf(layout: layout)));
	}

	[TestMethod]
	public void Raf_CropOutsideTheImage_IsIgnored()
	{
		Assert.AreEqual(16, RafDecoder.Decode(Raf(crop: [0, 0, 8, 0])).Width);
		Assert.AreEqual(16, RafDecoder.Decode(Raf(crop: [0, 10, 8, 16])).Width);
	}

	[TestMethod]
	public void Raf_HeaderTagsOutsideTheFile_AreIgnored()
	{
		var file = Raf(crop: [0, 0, 8, 8]);
		PutBe(file, 92, 0);
		Assert.AreEqual(16, RafDecoder.Decode(file).Width);
		PutBe(file, 92, 100000);
		Assert.AreEqual(16, RafDecoder.Decode(file).Width);
	}

	private static byte[] RafWithPreviewExif(byte[] tiffBytes)
	{
		var file = Raf();
		var jpegOffset = file.Length;
		var length = tiffBytes.Length + 8;
		var jpeg = new List<byte> { 0xff, 0xd8, 0xff, 0xe1, ( byte ) ( length >> 8 ), ( byte ) length };
		jpeg.AddRange(Encoding.ASCII.GetBytes("Exif\0\0"));
		jpeg.AddRange(tiffBytes);
		jpeg.AddRange(new byte[16]);
		Array.Resize(ref file, file.Length + jpeg.Count);
		jpeg.CopyTo(file, jpegOffset);
		PutBe(file, 84, ( uint ) jpegOffset);
		return file;
	}

	[TestMethod]
	public void Raf_Orientation_IsTakenFromThePreviewExif()
	{
		var tiff = new SyntheticTiff();
		var exif = tiff.Finish(tiff.WriteIfd([SyntheticNef.Short(274, 8)]));
		Assert.AreEqual(8, RafDecoder.Decode(RafWithPreviewExif(exif)).Orientation);

		// no IFD at all, and an Exif block that is not a TIFF
		var empty = new SyntheticTiff().Finish(0);
		Assert.AreEqual(1, RafDecoder.Decode(RafWithPreviewExif(empty)).Orientation);
		Assert.AreEqual(1, RafDecoder.Decode(RafWithPreviewExif(new byte[24])).Orientation);
	}

	[TestMethod]
	public void Raf_BlackLevelTagThatIsGone_UsesZero()
	{
		var file = Raf();
		var meta = ( int ) ( ( file[100] << 24 ) | ( file[101] << 16 ) | ( file[102] << 8 ) | file[103] );
		for ( var i = meta + 28; i < meta + 200; i += 12 )
		{
			if ( file[i] == 0x0a && file[i + 1] == 0xf0 )
			{
				file[i + 1] = 0xff;
			}
		}

		Assert.AreEqual(0, RafDecoder.Decode(file).BlackLevel[0]);
	}

	[TestMethod]
	public void Raf_HeaderTagLongerThanTheFile_EndsTheList()
	{
		var file = Raf(crop: [0, 0, 8, 8]);
		var tags = ( int ) ( ( file[92] << 24 ) | ( file[93] << 16 ) | ( file[94] << 8 ) | file[95] );
		// the first tag now claims 60000 bytes; the crop that follows it is never read
		file[tags + 6] = 0xEA;
		file[tags + 7] = 0x60;
		Assert.AreEqual(16, RafDecoder.Decode(file).Width);
	}
}
