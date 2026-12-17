using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Decoders;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>DNG tags around the pixel data: colour, levels, crops and how the raw IFD is chosen</summary>
[TestClass]
public sealed class DngMetadataTest
{
	private static readonly int[] CropFromOne = [1, 1, 8, 8];
	private static readonly int[] CropFromTwo = [2, 2, 8, 8];

	private const int Size = 16;

	private static readonly uint[] Identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];

	private static byte[] Block => DngBlocksTest.Le16(DngBlocksTest.Pattern());

	private static List<Entry> Base(int bits = 16) => DngBlocksTest.Common(Size, Size, bits, 1);

	private static byte[] Build(List<Entry> entries) =>
		DngBlocksTest.Build(entries, false, false, Block);

	private static Entry Fraction(ushort tag, ushort type, int denominator, params int[] numerators)
	{
		var bytes = new List<byte>();
		foreach ( var n in numerators )
		{
			bytes.AddRange(BitConverter.GetBytes(n));
			bytes.AddRange(BitConverter.GetBytes(denominator));
		}

		return new Entry(tag, type, ( uint ) numerators.Length, bytes.ToArray());
	}

	[TestMethod]
	public void Metadata_AllTags_AreReadAndCropsCombine()
	{
		var entries = Base();
		entries.AddRange(
		[
			SyntheticNef.Ascii(271, "Maker"), SyntheticNef.Ascii(272, "Model"),
			SyntheticNef.Short(274, 6),
			SyntheticTiff.Rational(50721, Identity),
			SyntheticTiff.Rational(50728, 1, 2, 3),
			Fraction(50730, 10, 100, 50),
			SyntheticTiff.Rational(50719, 1, 1), SyntheticTiff.Rational(50720, 8, 8),
			SyntheticNef.Long(50829, 2), // placeholder replaced below
		]);
		entries.RemoveAt(entries.Count - 1);
		entries.Add(new Entry(50829, 4, 4, [2, 0, 0, 0, 2, 0, 0, 0, 14, 0, 0, 0, 14, 0, 0, 0]));
		entries.Add(SyntheticNef.Short(50713, 2, 2));
		entries.Add(SyntheticNef.Short(50714, 1, 2, 3, 4));

		var raw = DngDecoder.Decode(Build(entries));
		Assert.AreEqual("Maker", raw.Make);
		Assert.AreEqual("Model", raw.Model);
		Assert.AreEqual(12, raw.Width);
		Assert.AreEqual(12, raw.Height);
		Assert.AreEqual(6, raw.Orientation);
		Assert.AreEqual(0.5, raw.BaselineExposure, 1e-9);
		Assert.AreSequenceEqual(CropFromOne, raw.DefaultCrop!);
		Assert.AreSequenceEqual(new double[] { 1, 2, 3, 4 }, raw.BlackLevel);
		Assert.HasCount(9, raw.ColorMatrix!);
		Assert.AreSequenceEqual(new double[] { 1, 2, 3 }, raw.AsShotNeutral!);
	}

	[TestMethod]
	public void BlackLevel_WithoutRepeatDimensions_UsesTheAverage()
	{
		var one = Base();
		one.Add(SyntheticNef.Short(50714, 64));
		Assert.AreSequenceEqual(new double[] { 64, 64, 64, 64 }, DngDecoder.Decode(Build(one)).BlackLevel);

		var two = Base();
		two.Add(SyntheticNef.Short(50714, 10, 30));
		Assert.AreEqual(20, DngDecoder.Decode(Build(two)).BlackLevel[3]);
	}

	[TestMethod]
	public void WhiteLevel_Missing_UsesTheBitDepth()
	{
		var entries = Base(12);
		entries.RemoveAll(e => e.Tag == 50717);
		var file = DngBlocksTest.Build(entries, false, false, DngBlocksTest.Le16(new ushort[Size * Size]));
		Assert.AreEqual(4095, DngDecoder.Decode(file).WhiteLevel);
	}

	[TestMethod]
	public void WhitePoint_WithColorMatrix_GivesTheNeutral()
	{
		var entries = Base();
		entries.Add(SyntheticTiff.Rational(50721, Identity));
		entries.Add(Fraction(50729, 5, 10000, 3127, 3290));
		var raw = DngDecoder.Decode(Build(entries));
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(3127 / 3290.0, raw.AsShotNeutral![0], 1e-6);
	}

	[TestMethod]
	public void WhitePoint_WithoutMatrixOrWithZero_GivesNoNeutral()
	{
		var noMatrix = Base();
		noMatrix.Add(Fraction(50729, 5, 10000, 3127, 3290));
		Assert.IsNull(DngDecoder.Decode(Build(noMatrix)).AsShotNeutral);

		var zero = Base();
		zero.Add(SyntheticTiff.Rational(50721, Identity));
		zero.Add(Fraction(50729, 5, 10000, 3127, 0));
		Assert.IsNull(DngDecoder.Decode(Build(zero)).AsShotNeutral);
	}

	[TestMethod]
	public void SecondColorMatrix_IsUsedForD65()
	{
		var entries = Base();
		entries.Add(SyntheticTiff.Rational(50721, Identity));
		entries.Add(SyntheticTiff.Rational(50722, 2, 0, 0, 0, 2, 0, 0, 0, 2));
		entries.Add(SyntheticNef.Short(50779, 21));
		Assert.AreEqual(2, DngDecoder.Decode(Build(entries)).ColorMatrix![0]);

		var other = Base();
		other.Add(SyntheticTiff.Rational(50721, Identity));
		other.Add(SyntheticTiff.Rational(50722, 2, 0, 0, 0, 2, 0, 0, 0, 2));
		other.Add(SyntheticNef.Short(50779, 17));
		Assert.AreEqual(1, DngDecoder.Decode(Build(other)).ColorMatrix![0]);
	}

	[TestMethod]
	public void SecondColorMatrix_IsUsedForOtherDaylightIlluminants()
	{
		var entries = Base();
		entries.Add(SyntheticNef.Short(50778, 17));
		entries.Add(SyntheticTiff.Rational(50721, Identity));
		entries.Add(SyntheticTiff.Rational(50722, 2, 0, 0, 0, 2, 0, 0, 0, 2));
		entries.Add(SyntheticNef.Short(50779, 23));
		Assert.AreEqual(2, DngDecoder.Decode(Build(entries)).ColorMatrix![0]);
	}

	[TestMethod]
	public void CameraCalibrationAndAnalogBalance_ScaleTheColorMatrix()
	{
		var entries = Base();
		entries.Add(SyntheticTiff.Rational(50721, Identity));
		entries.Add(SyntheticTiff.Rational(50723, 2, 0, 0, 0, 1, 0, 0, 0, 1));
		entries.Add(SyntheticTiff.Rational(50727, 1, 3, 1));
		var matrix = DngDecoder.Decode(Build(entries)).ColorMatrix!;
		Assert.AreEqual(2, matrix[0]);
		Assert.AreEqual(3, matrix[4]);
		Assert.AreEqual(1, matrix[8]);
		Assert.AreEqual(0, matrix[1]);
	}

	[TestMethod]
	public void BlackLevelDeltas_AreAddedAsTheirMean()
	{
		var entries = Base();
		entries.Add(SyntheticNef.Short(50714, 64));
		entries.Add(SyntheticTiff.Rational(50715, 2, 4));
		entries.Add(SyntheticTiff.Rational(50716, 1, 1, 1));
		Assert.AreSequenceEqual(new double[] { 68, 68, 68, 68 },
			DngDecoder.Decode(Build(entries)).BlackLevel);
	}

	[TestMethod]
	public void ImplausibleCropsAndOrientation_AreIgnored()
	{
		var entries = Base();
		entries.Add(SyntheticNef.Short(274, 9));
		// active area beyond the image, and a default crop as large as the image
		entries.Add(new Entry(50829, 4, 4, [0, 0, 0, 0, 0, 0, 0, 0, 40, 0, 0, 0, 40, 0, 0, 0]));
		entries.Add(SyntheticTiff.Rational(50719, 0, 0));
		entries.Add(SyntheticTiff.Rational(50720, 16, 16));
		var raw = DngDecoder.Decode(Build(entries));
		Assert.AreEqual(Size, raw.Width);
		Assert.AreEqual(1, raw.Orientation);
		Assert.IsNull(raw.DefaultCrop);

		var wholeArea = Base();
		wholeArea.Add(new Entry(50829, 4, 4, [0, 0, 0, 0, 0, 0, 0, 0, 16, 0, 0, 0, 16, 0, 0, 0]));
		Assert.AreEqual(Size, DngDecoder.Decode(Build(wholeArea)).Width);
	}

	[TestMethod]
	public void MetadataOnIfd0_IsFoundWhenTheRawIfdIsASubIfd()
	{
		var tiff = new SyntheticTiff();
		var smallOffset = tiff.Append(DngBlocksTest.Le16(DngBlocksTest.Pattern(8, 8)));
		var bigOffset = tiff.Append(Block);

		List<Entry> RawIfd(int size, int offset) =>
		[
			SyntheticNef.Long(256, (uint) size), SyntheticNef.Long(257, (uint) size),
			SyntheticNef.Short(258, 16), SyntheticNef.Short(259, 1), SyntheticNef.Short(262, 32803),
			SyntheticNef.Long(273, (uint) offset), SyntheticNef.Long(279, (uint) ( size * size * 2 )),
			SyntheticNef.Short(33421, 2, 2), new(33422, 1, 4, [0, 1, 1, 2])
		];

		var small = tiff.WriteIfd(RawIfd(8, smallOffset));
		var big = tiff.WriteIfd(RawIfd(Size, bigOffset));
		var ifd0 = new List<Entry>
		{
			SyntheticNef.Undefined(50706, [1, 4, 0, 0]),
			SyntheticNef.Short(262, 2),
			new(330, 4, 2, [..BitConverter.GetBytes((uint) small), ..BitConverter.GetBytes((uint) big)]),
			SyntheticTiff.Rational(50721, Identity),
			SyntheticTiff.Rational(50728, 1, 1, 1),
			Fraction(50730, 10, 1, 1),
			SyntheticTiff.Rational(50719, 2, 2), SyntheticTiff.Rational(50720, 8, 8)
		};
		var raw = DngDecoder.Decode(tiff.Finish(tiff.WriteIfd(ifd0)));
		Assert.AreEqual(Size, raw.Width);
		Assert.IsNotNull(raw.ColorMatrix);
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(1, raw.BaselineExposure);
		Assert.AreSequenceEqual(CropFromTwo, raw.DefaultCrop!);
	}

	[TestMethod]
	public void BigEndianFile_ReadsDeflatedPredictedWords()
	{
		var pixels = DngBlocksTest.Pattern();
		var bytes = DngBlocksTest.Le16(DngBlocksTest.Differences(pixels, Size, 1));
		for ( var i = 0; i < bytes.Length; i += 2 )
		{
			(bytes[i], bytes[i + 1]) = (bytes[i + 1], bytes[i]);
		}

		var entries = DngBlocksTest.Common(Size, Size, 16, 8);
		entries.Add(SyntheticNef.Short(317, 2));
		var file = DngBlocksTest.Build(entries, false, true, DngBlocksTest.Compress(bytes));
		Assert.AreSequenceEqual(pixels, DngDecoder.Decode(file).Mosaic);

		var plain = DngBlocksTest.Common(Size, Size, 16, 1);
		var swapped = DngBlocksTest.Le16(pixels);
		for ( var i = 0; i < swapped.Length; i += 2 )
		{
			(swapped[i], swapped[i + 1]) = (swapped[i + 1], swapped[i]);
		}

		Assert.AreSequenceEqual(pixels,
			DngDecoder.Decode(DngBlocksTest.Build(plain, false, true, swapped)).Mosaic);
	}

	[TestMethod]
	public void UnsupportedFiles_Throw()
	{
		var notDng = Base();
		notDng.RemoveAll(e => e.Tag == 50706);
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(notDng)));
		Assert.IsFalse(DngDecoder.IsDng(Build(notDng)));
		Assert.IsFalse(DngDecoder.IsDng(new byte[4]));
		Assert.IsTrue(DngDecoder.IsDng(Build(Base())));

		var noCfa = Base();
		noCfa.RemoveAll(e => e.Tag == 262);
		noCfa.Add(SyntheticNef.Short(262, 2));
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(noCfa)));

		var threeByThree = Base();
		threeByThree.RemoveAll(e => e.Tag == 33421);
		threeByThree.Add(SyntheticNef.Short(33421, 3, 3));
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(threeByThree)));

		var badColour = Base();
		badColour.RemoveAll(e => e.Tag == 33422);
		badColour.Add(new Entry(33422, 1, 4, [0, 1, 1, 7]));
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(badColour)));

		var empty = DngBlocksTest.Common(0, Size, 16, 1);
		Assert.ThrowsExactly<InvalidDataException>(() => DngDecoder.Decode(Build(empty)));
	}

	[TestMethod]
	public void CorruptHeader_IsNotDng()
	{
		var file = new byte[32];
		file[0] = file[1] = ( byte ) 'I';
		file[2] = 42;
		file[4] = 0xF0;
		file[5] = 0xFF;
		Assert.IsFalse(DngDecoder.IsDng(file));
	}

	[TestMethod]
	public void MissingOrMismatchedStripTags_Throw()
	{
		var noStrips = new SyntheticTiff();
		var entries = Base();
		Assert.ThrowsExactly<InvalidDataException>(() =>
			DngDecoder.Decode(noStrips.Finish(noStrips.WriteIfd(entries))));

		var noCounts = new SyntheticTiff();
		var onlyOffsets = Base();
		onlyOffsets.Add(SyntheticNef.Long(273, 8));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			DngDecoder.Decode(noCounts.Finish(noCounts.WriteIfd(onlyOffsets))));

		var mismatch = new SyntheticTiff();
		var uneven = Base();
		uneven.Add(new Entry(273, 4, 2, new byte[8]));
		uneven.Add(SyntheticNef.Long(279, 8));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			DngDecoder.Decode(mismatch.Finish(mismatch.WriteIfd(uneven))));
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(17)]
	public void UnsupportedBitDepth_Throws(int bits)
	{
		var entries = DngBlocksTest.Common(Size, Size, bits, 1);
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(entries)));
	}

	[TestMethod]
	public void LosslessJpeg_WithFourHalfSizeComponents_IsInterleavedIntoQuads()
	{
		var quads = new ushort[8 * 8 * 4];
		for ( var i = 0; i < quads.Length; i++ )
		{
			quads[i] = ( ushort ) ( 200 + ( ( i * 7 ) % 900 ) );
		}

		var jpeg = SonyCanonSyntheticTest.LosslessJpeg(quads, 8, 8, 4, 12);
		var raw = DngDecoder.Decode(DngBlocksTest.Build(
			DngBlocksTest.Common(Size, Size, 12, 7), false, false, jpeg));

		for ( var y = 0; y < 8; y++ )
		{
			for ( var x = 0; x < 8; x++ )
			{
				for ( var k = 0; k < 4; k++ )
				{
					Assert.AreEqual(quads[( ( ( y * 8 ) + x ) * 4 ) + k],
						raw.Mosaic[( ( ( ( y * 2 ) + ( k / 2 ) ) * Size ) + ( x * 2 ) + ( k % 2 ) )]);
				}
			}
		}
	}

	[TestMethod]
	public void HeaderWithoutADirectory_IsNoDng()
	{
		byte[] file = [( byte ) 'I', ( byte ) 'I', 42, 0, 0, 0, 0, 0];
		Assert.IsFalse(DngDecoder.IsDng(file));
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(file));
	}

	[TestMethod]
	public void CfaLayoutThatIsNotTwoByTwo_IsNotSupported()
	{
		Entry[][] variants =
		[
			[],
			[SyntheticNef.Short(33421, 2, 2, 2)],
			[SyntheticNef.Short(33421, 3, 2)],
			[SyntheticNef.Short(33421, 2, 3)]
		];
		foreach ( var variant in variants )
		{
			var entries = Base();
			entries.RemoveAll(e => e.Tag == 33421);
			entries.AddRange(variant);
			Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(entries)));
		}

		var missing = Base();
		missing.RemoveAll(e => e.Tag == 33422);
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(missing)));

		var short3 = Base();
		short3.RemoveAll(e => e.Tag == 33422);
		short3.Add(new Entry(33422, 1, 3, [0, 1, 1]));
		Assert.ThrowsExactly<NotSupportedException>(() => DngDecoder.Decode(Build(short3)));
	}

	[TestMethod]
	public void DefaultCropWithTooFewValues_IsIgnored()
	{
		var originOnly = Base();
		originOnly.Add(SyntheticTiff.Rational(50719, 2));
		originOnly.Add(SyntheticTiff.Rational(50720, 8, 8));
		Assert.IsNull(DngDecoder.Decode(Build(originOnly)).DefaultCrop);

		var originWithoutSize = Base();
		originWithoutSize.Add(SyntheticTiff.Rational(50719, 2, 2));
		Assert.IsNull(DngDecoder.Decode(Build(originWithoutSize)).DefaultCrop);

		var sizeOnly = Base();
		sizeOnly.Add(SyntheticTiff.Rational(50719, 2, 2));
		sizeOnly.Add(SyntheticTiff.Rational(50720, 8));
		Assert.IsNull(DngDecoder.Decode(Build(sizeOnly)).DefaultCrop);
	}
}
