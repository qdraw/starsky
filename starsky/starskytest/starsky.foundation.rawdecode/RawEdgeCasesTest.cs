using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Codecs;
using global::starsky.foundation.rawdecode.Decoders;
using global::starsky.foundation.rawdecode.Processing;
using global::starsky.foundation.rawdecode.Tiff;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Error paths and rarely used branches of the container readers and small helpers</summary>
[TestClass]
public sealed class RawEdgeCasesTest
{
	#region TiffReader

	private static TiffIfd Ifd(params Entry[] entries)
	{
		var tiff = new SyntheticTiff();
		var bytes = tiff.Finish(tiff.WriteIfd(entries.ToList()));
		var reader = new TiffReader(bytes);
		return reader.ReadIfdAt(reader.U32(4));
	}

	[TestMethod]
	public void Ascii_TooLong_IsEmptyAndWithoutTerminatorIsKept()
	{
		var ifd = Ifd(new Entry(271, 2, 5000, new byte[5000]),
			new Entry(272, 2, 5, "  abc"u8.ToArray()));
		Assert.AreEqual(string.Empty, ifd.Ascii(271));
		Assert.AreEqual("abc", ifd.Ascii(272));
	}

	[TestMethod]
	public void Arw2_WidthOfThirtyOneModuloThirtyTwo_StaysInsideTheRow()
	{
		var data = new byte[63 * 2];
		var curve = new ushort[4096];
		var result = SonyArw2Decoder.Decode(data, 0, data.Length, 63, 2, curve);
		Assert.HasCount(126, result);
	}

	[TestMethod]
	public void Doubles_OfTypeDouble_AreReadInBothByteOrders()
	{
		var little = BitConverter.GetBytes(0.5);
		Assert.AreEqual(0.5, Ifd(new Entry(300, 12, 1, little)).Doubles(300)![0]);

		var tiff = new SyntheticTiff(bigEndian: true);
		var bytes = tiff.Finish(tiff.WriteIfd([new Entry(300, 12, 1, little)]));
		var reader = new TiffReader(bytes);
		Assert.AreEqual(0.5, reader.ReadIfdAt(reader.U32(4)).Doubles(300)![0]);
	}

	[TestMethod]
	public void MosaicCrop_WithValuesNearIntMax_IsNotInside()
	{
		Assert.IsFalse(MosaicCrop.IsSmallerWindow(int.MaxValue, 0, int.MaxValue, 10, 100, 100));
	}

	private static global::starsky.foundation.rawdecode.Models.RawImage Tiny(
		double[]? neutral = null, int[]? crop = null, int orientation = 1) => new()
		{
			Width = 4,
			Height = 4,
			Mosaic = Enumerable.Repeat(( ushort ) 8000, 16).ToArray(),
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [0, 0, 0, 0],
			WhiteLevel = 16383,
			AsShotNeutral = neutral,
			DefaultCrop = crop,
			Orientation = orientation
		};

	[TestMethod]
	public void Render_WithNanNeutral_FallsBackToNoWhiteBalance()
	{
		var withNan = RawRenderer.Render(Tiny([double.NaN, 1, 1]));
		var without = RawRenderer.Render(Tiny([1, 1, 1]));
		Assert.AreEqual(Convert.ToBase64String(without.Pixels), Convert.ToBase64String(withNan.Pixels));
	}

	[TestMethod]
	[DataRow(int.MaxValue, 0, int.MaxValue, 10)]
	[DataRow(-1, 0, 2, 2)]
	[DataRow(0, 0, 0, 2)]
	[DataRow(3, 3, 4, 4)]
	public void Render_WithCropOutsideTheFrame_UsesTheWholeImage(int x, int y, int w, int h)
	{
		var image = RawRenderer.Render(Tiny(crop: [x, y, w, h]));
		Assert.AreEqual(4, image.Width);
		Assert.AreEqual(4, image.Height);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(9)]
	[DataRow(-3)]
	public void Render_WithOrientationOutsideOneToEight_IsUpright(int orientation)
	{
		var image = RawRenderer.Render(Tiny(orientation: orientation));
		Assert.AreEqual(4, image.Width);
		Assert.AreEqual(4, image.Height);
	}

	[TestMethod]
	public void ImplausibleCounts_Throw()
	{
		var huge = new Entry(300, 4, 20_000_000, [0, 0, 0, 0]);
		var ifd = Ifd(huge);
		Assert.ThrowsExactly<InvalidDataException>(() => ifd.UInts(300));
		Assert.ThrowsExactly<InvalidDataException>(() => ifd.Doubles(300));

		var file = new byte[64];
		file[0] = file[1] = ( byte ) 'I';
		file[2] = 42;
		file[4] = 8;
		file[8] = 0xD0;
		file[9] = 0x07; // 2000 entries
		var reader = new TiffReader(file);
		Assert.ThrowsExactly<InvalidDataException>(() => reader.ReadIfdAt(8));
	}

	[TestMethod]
	public void Values_OfEveryIntegerType_AreRead()
	{
		var ifd = Ifd(
			new Entry(300, 8, 1, BitConverter.GetBytes(( short ) -2)),
			new Entry(301, 1, 2, [7, 9]),
			new Entry(302, 9, 1, BitConverter.GetBytes(70000)),
			new Entry(303, 13, 1, BitConverter.GetBytes(5u)));
		Assert.AreEqual(65534u, ifd.UInt(300, 0));
		Assert.AreSequenceEqual(new uint[] { 7, 9 }, ifd.UInts(301)!);
		Assert.AreEqual(70000u, ifd.UInt(302, 0));
		Assert.AreEqual(5u, ifd.UInt(303, 0));
		Assert.AreEqual(3u, ifd.UInt(999, 3));
	}

	[TestMethod]
	public void Doubles_OfEveryNumericType_AreConverted()
	{
		byte[] Rational(int a, int b) => [.. BitConverter.GetBytes(a), .. BitConverter.GetBytes(b)];
		var ifd = Ifd(
			new Entry(300, 5, 1, Rational(3, 0)),
			new Entry(301, 5, 1, Rational(3, 2)),
			new Entry(302, 10, 1, Rational(-3, 0)),
			new Entry(303, 10, 1, Rational(-3, 2)),
			new Entry(304, 11, 1, BitConverter.GetBytes(1.5f)),
			new Entry(305, 8, 1, BitConverter.GetBytes(( short ) -5)),
			new Entry(306, 9, 1, BitConverter.GetBytes(-7)),
			new Entry(307, 1, 1, [200]));
		Assert.AreEqual(0, ifd.Doubles(300)![0]);
		Assert.AreEqual(1.5, ifd.Doubles(301)![0]);
		Assert.AreEqual(0, ifd.Doubles(302)![0]);
		Assert.AreEqual(-1.5, ifd.Doubles(303)![0]);
		Assert.AreEqual(1.5, ifd.Doubles(304)![0]);
		Assert.AreEqual(-5, ifd.Doubles(305)![0]);
		Assert.AreEqual(-7, ifd.Doubles(306)![0]);
		Assert.AreEqual(200, ifd.Doubles(307)![0]);
	}

	[TestMethod]
	public void ExifCfa_WithoutExifIfd_IsNull()
	{
		var tiff = new SyntheticTiff();
		var bytes = tiff.Finish(tiff.WriteIfd([SyntheticNef.Long(256, 4)]));
		var reader = new TiffReader(bytes);
		Assert.IsNull(ExifCfa.Read(reader, reader.ReadIfdAt(reader.U32(4))));
	}

	#endregion

	#region Small helpers

	[TestMethod]
	public void MeanPerCell_OfAnEmptyRegion_IsNull()
	{
		Assert.IsNull(MosaicCrop.MeanPerCell(new ushort[16], 4, 2, 2, 2, 2));
	}

	[TestMethod]
	public void FritschCarlson_AtAPlateau_UsesAFlatTangent()
	{
		var slopes = ToneCurve.FritschCarlson([0, 1, 2, 3], [0, 1, 1, 2]);
		Assert.AreEqual(0, slopes[1]);
		Assert.AreEqual(0, slopes[2]);
	}

	[TestMethod]
	public void Demosaic_WhenAColourIsMissing_FillsItWithZero()
	{
		var rgb = Demosaic.Bilinear(new ushort[8 * 8], 8, 8, [0, 0, 0, 0]);
		Assert.AreEqual(0, rgb[1]);
	}

	[TestMethod]
	public void Adapter_ExposesItsName()
	{
		var adapter = new RawDecoderAdapter("x", _ => false, _ => throw new NotSupportedException());
		Assert.AreEqual("x", adapter.Name);
		Assert.IsFalse(adapter.CanDecode([]));
	}

	private static ushort[] Tile(int a, int b, int c, int d, int size = 24)
	{
		var mosaic = new ushort[size * size];
		for ( var y = 0; y < size; y++ )
		{
			for ( var x = 0; x < size; x++ )
			{
				mosaic[( y * size ) + x] = ( ushort ) ( ( y & 1 ) == 0 ? ( x & 1 ) == 0 ? a : b : ( x & 1 ) == 0 ? c : d );
			}
		}

		return mosaic;
	}

	[TestMethod]
	public void CfaDetector_ChoosesTheOrderThatMakesTheWhiteBalanceNeutral()
	{
		double[] black = [0, 0, 0, 0];
		// green on cells 0 and 3, the other diagonal holds red/blue of different strength
		var mosaic = Tile(2000, 1000, 400, 2000);
		Assert.AreSequenceEqual(new byte[] { 1, 0, 2, 1 },
			CfaDetector.Detect(mosaic, 24, 24, black, [0.5, 1, 0.4])!);
		Assert.AreSequenceEqual(new byte[] { 1, 2, 0, 1 },
			CfaDetector.Detect(mosaic, 24, 24, black, [0.4, 1, 0.5])!);
	}

	[TestMethod]
	public void CfaDetector_WhenEvidenceIsWeak_ReturnsNull()
	{
		double[] black = [0, 0, 0, 0];
		var mosaic = Tile(2000, 700, 700, 2000);
		// red and blue look alike, so either order fits
		Assert.IsNull(CfaDetector.Detect(mosaic, 24, 24, black, [1, 1, 1]));
		// gains that cannot be inverted
		Assert.IsNull(CfaDetector.Detect(Tile(2000, 1000, 400, 2000), 24, 24, black, [-1, 1, 1]));
		// nothing above the black level
		Assert.IsNull(CfaDetector.Detect(Tile(2000, 1000, 400, 2000), 24, 24,
			[0, 1000, 400, 0], [0.5, 1, 0.4]));
	}

	[TestMethod]
	public void DetectWhiteLevel_OfAnEmptyMosaic_IsTheNominalLevel()
	{
		Assert.AreEqual(4095, CfaDetector.DetectWhiteLevel([], 4095, [0, 0, 0, 0]));
	}

	[TestMethod]
	public void SonyArw2_LargeSpread_UsesAShiftedDelta()
	{
		var data = new byte[32];
		var word = 2000u | ( 0u << 11 ) | ( 0u << 22 ) | ( 1u << 26 );
		BitConverter.GetBytes(word).CopyTo(data, 0);
		BitConverter.GetBytes(word).CopyTo(data, 16);
		var curve = new ushort[0x4001];
		for ( var i = 0; i < curve.Length; i++ )
		{
			curve[i] = ( ushort ) i;
		}

		Assert.HasCount(32, SonyArw2Decoder.Decode(data, 0, 32, 32, 1, curve));
		Assert.ThrowsExactly<InvalidDataException>(() => SonyArw2Decoder.Decode(data, 0, 10, 32, 1, curve));
		Assert.ThrowsExactly<InvalidDataException>(() => SonyArw2Decoder.Decode(data, 0, 32, 32, 1, new ushort[100]));
	}

	#endregion

	#region Fuji

	private static byte[] FujiStream(int dataLength, byte[]? data = null)
	{
		var header = new byte[32 + dataLength];
		header[0] = 0x49;
		header[1] = 0x53;
		header[2] = 1;
		header[3] = 16;
		header[4] = 12;
		header[6] = 6;
		header[7] = 3;
		header[10] = 24;
		header[11] = 3;
		header[13] = 1;
		header[15] = 1;
		header[19] = ( byte ) dataLength;
		data?.CopyTo(header, 32);
		return header;
	}

	private static readonly byte[] XTrans =
	[
		1, 0, 2, 1, 2, 0, 2, 1, 1, 0, 1, 1, 0, 1, 1, 2, 1, 1,
		1, 2, 0, 1, 0, 2, 0, 1, 1, 2, 1, 1, 2, 1, 1, 0, 1, 1
	];

	private static void DecodeFuji(byte[] stream) =>
		FujiCompressedDecoder.Decode(stream, 0, stream.Length,
			FujiCompressedDecoder.ReadHeader(stream, 0), XTrans);

	[TestMethod]
	public void Fuji_Signature_NeedsEnoughData()
	{
		Assert.IsFalse(FujiCompressedDecoder.HasSignature(new byte[8], 0));
		Assert.IsFalse(FujiCompressedDecoder.HasSignature(new byte[32], -1));
	}

	[TestMethod]
	public void Fuji_BlockTableOutsideTheFile_Throws()
	{
		var stream = FujiStream(0);
		Array.Resize(ref stream, 18);
		Assert.ThrowsExactly<InvalidDataException>(() => DecodeFuji(stream));
	}

	[TestMethod]
	public void Fuji_DataThatEndsEarly_Throws()
	{
		var stream = FujiStream(6, [0xff, 0xff, 0xff, 0xff, 0xff, 0xff]);
		Assert.ThrowsExactly<InvalidDataException>(() => DecodeFuji(stream));
	}

	[TestMethod]
	public void Fuji_RawCodeBeyondTheRange_Throws()
	{
		// forty zero bits take the escape route, then twelve ones make the largest raw code
		var stream = FujiStream(7, [0, 0, 0, 0, 0, 0xff, 0xf8]);
		Assert.ThrowsExactly<InvalidDataException>(() => DecodeFuji(stream));
	}

	#endregion

	#region NEF containers

	private static int NoteStart(byte[] file) =>
		file.AsSpan().IndexOf("Nikon\0"u8);

	private static byte[] NefWithNote(Action<byte[], int>? change = null, bool exifZero = false)
	{
		var file = SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(new ushort[64]), "NIKON",
			"NIKON D3", [SyntheticNef.Short(0x3d, 400, 400, 400, 400)]);
		if ( exifZero )
		{
			SyntheticTiff.PatchValue(file, 34665, 0);
		}

		change?.Invoke(file, NoteStart(file));
		return file;
	}

	[TestMethod]
	public void Nef_MakerNoteThatIsMissingOrDamaged_IsIgnored()
	{
		// black level lives in the note: without it the level stays zero
		Assert.AreEqual(100, RawDecoder.Decode(NefWithNote()).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote(exifZero: true)).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote((f, i) => f[i] = ( byte ) 'X')).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote((f, i) => f[i + 6] = 3)).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote((f, i) => f[i + 10] = ( byte ) 'X')).BlackLevel[0]);
	}

	#endregion

	#region RAF containers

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

	#endregion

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
