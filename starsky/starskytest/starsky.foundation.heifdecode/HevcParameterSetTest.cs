using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcParameterSetTest
{
	/// <summary>Parses an x265 Annex B stream as a HEIF item: parameter sets travel inside the sample</summary>
	private static HevcPicture ParseStream(byte[] annexB)
	{
		var config = new HevcConfig(0, 0, 1, 8, 8, 4, []);
		return HevcPicture.Parse(config,
			SyntheticHevc.LengthPrefixed(SyntheticHevc.SplitAnnexB(annexB)));
	}

	// ---- real encoder output; the expected numbers are from ffmpeg's trace_headers ----

	[TestMethod]
	public void X265_8BitWithWavefronts()
	{
		var picture = ParseStream(HevcTestStreams.A8BitWpp);
		var sps = picture.Sps;
		Assert.AreEqual(64, sps.Width);
		Assert.AreEqual(64, sps.Height);
		Assert.AreEqual(64, sps.OutputWidth);
		Assert.AreEqual(1, sps.ChromaFormatIdc);
		Assert.AreEqual(1, sps.ChromaArrayType);
		Assert.AreEqual(8, sps.BitDepthLuma);
		Assert.AreEqual(8, sps.BitDepthChroma);
		Assert.AreEqual(4, sps.Log2CtbSize);
		Assert.AreEqual(3, sps.Log2MinCbSize);
		Assert.AreEqual(2, sps.Log2MinTbSize);
		Assert.AreEqual(4, sps.Log2MaxTbSize);
		Assert.AreEqual(4, sps.PicWidthInCtbs);
		Assert.AreEqual(16, sps.PicSizeInCtbs);
		Assert.AreEqual(3, sps.ProfileIdc);
		Assert.AreEqual(30, sps.LevelIdc);
		Assert.IsFalse(sps.SaoEnabled);
		Assert.IsFalse(sps.ScalingListEnabled);
		Assert.IsTrue(sps.StrongIntraSmoothingEnabled);
		Assert.IsNotNull(sps.Vui);
		Assert.IsFalse(sps.Vui.VideoFullRange);

		Assert.IsTrue(picture.Pps.EntropyCodingSyncEnabled);
		Assert.IsFalse(picture.Pps.TilesEnabled);
		Assert.AreEqual(0, picture.Pps.InitQpMinus26);

		Assert.HasCount(1, picture.Slices);
		var slice = picture.Slices[0];
		Assert.IsTrue(slice.Header.FirstSliceSegmentInPic);
		Assert.AreEqual(SliceType.I, slice.Header.SliceType);
		Assert.AreEqual(9, slice.Header.SliceQpDelta);
		Assert.AreEqual(35, slice.Header.SliceQpY(picture.Pps));
		Assert.IsTrue(slice.Header.LoopFilterAcrossSlicesEnabled);
		// 4 CTB rows: one substream per row
		Assert.HasCount(3, slice.Header.EntryPointOffsets);
		Assert.IsGreaterThan(0, slice.Header.DataOffset);
		var substreams = slice.Header.EntryPointOffsets.Sum();
		Assert.IsLessThan(slice.Data.Length + slice.Rbsp.RemovedPositions.Length, substreams);
	}

	[TestMethod]
	public void X265_10BitWithConformanceWindow()
	{
		var sps = ParseStream(HevcTestStreams.B10BitCrop).Sps;
		Assert.AreEqual(72, sps.Width);
		Assert.AreEqual(40, sps.Height);
		Assert.AreEqual(2, sps.CropRight);
		Assert.AreEqual(2, sps.CropBottom);
		Assert.AreEqual(0, sps.CropLeft);
		Assert.AreEqual(70, sps.OutputWidth);
		Assert.AreEqual(38, sps.OutputHeight);
		Assert.AreEqual(10, sps.BitDepthLuma);
		Assert.AreEqual(10, sps.BitDepthChroma);
		Assert.AreEqual(12, sps.QpBdOffsetY);
		Assert.AreEqual(5, sps.Log2CtbSize);
		Assert.AreEqual(4, sps.ProfileIdc);
		Assert.AreEqual(3, sps.PicWidthInCtbs);
		Assert.AreEqual(2, sps.PicHeightInCtbs);
	}

	[TestMethod]
	public void X265_Gray()
	{
		var picture = ParseStream(HevcTestStreams.CGray);
		Assert.AreEqual(0, picture.Sps.ChromaFormatIdc);
		Assert.AreEqual(0, picture.Sps.ChromaArrayType);
		Assert.AreEqual(5, picture.Sps.Log2CtbSize);
		// no chroma: SAO chroma flag is never sent; the stream still parses to the slice data
		Assert.IsFalse(picture.Slices[0].Header.SaoChroma);
	}

	[TestMethod]
	public void X265_DefaultScalingListsSignHidingConstrainedIntra()
	{
		var picture = ParseStream(HevcTestStreams.DScalingList);
		Assert.IsTrue(picture.Sps.ScalingListEnabled);
		Assert.IsNotNull(picture.Sps.ScalingList);
		Assert.AreEqual(16, picture.Sps.ScalingList.Lists[0][0][3]);
		Assert.AreEqual(115, picture.Sps.ScalingList.Lists[1][0][63]);
		Assert.AreEqual(91, picture.Sps.ScalingList.Lists[3][3][63]);
		Assert.IsTrue(picture.Pps.SignDataHidingEnabled);
		Assert.IsTrue(picture.Pps.ConstrainedIntraPred);
	}

	[TestMethod]
	public void X265_VuiColourDescription()
	{
		var picture = ParseStream(HevcTestStreams.EVui);
		var vui = picture.Sps.Vui;
		Assert.IsNotNull(vui);
		Assert.IsTrue(vui.VideoFullRange);
		Assert.IsTrue(vui.ColourDescriptionPresent);
		Assert.AreEqual(1, vui.ColourPrimaries);
		Assert.AreEqual(1, vui.TransferCharacteristics);
		Assert.AreEqual(1, vui.MatrixCoefficients);
		Assert.AreEqual(6, picture.Sps.Log2CtbSize);
		Assert.AreEqual(1, picture.Sps.PicSizeInCtbs);
		Assert.IsEmpty(picture.Slices[0].Header.EntryPointOffsets);
	}

	[TestMethod]
	public void X265_SaoCuQpDeltaTransformSkipAndLossless()
	{
		var picture = ParseStream(HevcTestStreams.FTools);
		Assert.IsTrue(picture.Sps.SaoEnabled);
		Assert.IsTrue(picture.Pps.CuQpDeltaEnabled);
		Assert.AreEqual(0, picture.Pps.DiffCuQpDeltaDepth);
		Assert.IsTrue(picture.Pps.TransformSkipEnabled);
		Assert.IsTrue(picture.Pps.TransquantBypassEnabled);
		Assert.AreEqual(2, picture.Pps.Log2MaxTransformSkipSize);
		var header = picture.Slices[0].Header;
		Assert.IsTrue(header.SaoLuma);
		Assert.IsTrue(header.SaoChroma);
		Assert.AreEqual(1, header.SliceQpDelta);
	}

	[TestMethod]
	public void X265_ParameterSetsFromHvcCAreUsed()
	{
		var nals = SyntheticHevc.SplitAnnexB(HevcTestStreams.A8BitWpp);
		var config = new HevcConfig(3, 30, 1, 8, 8, 4,
			[.. nals.Where(n => ( n[0] >> 1 ) is 32 or 33 or 34).Select(n => new HevcNalUnit(n[0] >> 1, n))]);
		var sample = SyntheticHevc.LengthPrefixed(nals.Where(n => ( n[0] >> 1 ) is 19 or 20));

		var picture = HevcPicture.Parse(config, sample);
		Assert.AreEqual(64, picture.Sps.Width);
		Assert.HasCount(1, picture.Slices);
	}

	[TestMethod]
	public void X265_EveryTruncationAndCorruptByte_OnlyKnownExceptions()
	{
		var rejected = 0;
		foreach ( var stream in new[]
		         {
			         HevcTestStreams.A8BitWpp, HevcTestStreams.B10BitCrop, HevcTestStreams.FTools
		         } )
		{
			var nals = SyntheticHevc.SplitAnnexB(stream);
			// The headers are what is parsed: damage every byte of the first 160 bytes of each NAL
			foreach ( var nal in nals.Where(n => n.Length > 4) )
			{
				for ( var i = 0; i < Math.Min(160, nal.Length); i++ )
				{
					foreach ( var value in DamageValues )
					{
						var damaged = nals.Select(n => n == nal ? DamagedCopy(n, i, value) : n);
						rejected += ParseExpectingNoCrash(damaged);
					}

					rejected += ParseExpectingNoCrash(nals.Select(n => n == nal ? n[..i] : n));
				}
			}
		}

		Assert.IsGreaterThan(0, rejected);
	}

	private static byte[] DamagedCopy(byte[] source, int index, byte value)
	{
		var copy = ( byte[] ) source.Clone();
		copy[index] = value;
		return copy;
	}

	private static readonly byte[] DamageValues = [0x00, 0xFF, 0x55];

	/// <summary>1 when the damaged input was rejected (the only allowed failure), 0 when it still parsed</summary>
	private static int ParseExpectingNoCrash(IEnumerable<byte[]> nals)
	{
		try
		{
			HevcPicture.Parse(new HevcConfig(0, 0, 1, 8, 8, 4, []),
				SyntheticHevc.LengthPrefixed(nals.Where(n => n.Length >= 2)));
			return 0;
		}
		catch ( Exception exception ) when ( exception is InvalidDataException
			                                     or NotSupportedException )
		{
			return 1;
		}
	}

	// ---- hand written syntax ----

	[TestMethod]
	public void Sps_PlainValues()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = 128, Height = 96 }));
		Assert.AreEqual(128, sps.Width);
		Assert.AreEqual(96, sps.Height);
		Assert.AreEqual(5, sps.Log2CtbSize);
		Assert.AreEqual(3, sps.Log2MinCbSize);
		Assert.AreEqual(4, sps.PicWidthInCtbs);
		Assert.AreEqual(3, sps.PicHeightInCtbs);
		Assert.AreEqual(8, sps.Log2MaxPocLsb);
		Assert.AreEqual(4, sps.ProfileIdc);
		Assert.AreEqual(93, sps.LevelIdc);
		Assert.IsTrue(sps.AmpEnabled);
		Assert.AreEqual(1, sps.MaxTransformHierarchyDepthInter);
		Assert.AreEqual(2, sps.MaxTransformHierarchyDepthIntra);
		Assert.IsNull(sps.Vui);
		Assert.IsNull(sps.ScalingList);
	}

	[TestMethod]
	public void Sps_VuiWithHrdAndSubLayers_ReachesTheExtensionFlags()
	{
		// The range extension flags come after the VUI, so reading them proves the VUI and HRD
		// were consumed to the exact bit
		foreach ( var maxSubLayers in new[] { 0, 1, 2, 3 } )
		{
			var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions
			{
				Vui = true, MaxSubLayersMinus1 = maxSubLayers, RangeExtension = true
			}));
			Assert.IsTrue(sps.Vui!.VideoFullRange, $"{maxSubLayers}");
			Assert.AreEqual(1, sps.Vui.ColourPrimaries);
			Assert.AreEqual(13, sps.Vui.TransferCharacteristics);
			Assert.AreEqual(6, sps.Vui.MatrixCoefficients);
			Assert.IsTrue(sps.TransformSkipRotationEnabled, $"{maxSubLayers}");
			Assert.IsFalse(sps.TransformSkipContextEnabled);
			Assert.IsTrue(sps.ImplicitRdpcmEnabled);
			Assert.IsFalse(sps.ExplicitRdpcmEnabled);
			Assert.IsFalse(sps.ExtendedPrecisionProcessing);
			Assert.IsTrue(sps.IntraSmoothingDisabled);
			Assert.IsFalse(sps.HighPrecisionOffsetsEnabled);
			Assert.IsTrue(sps.PersistentRiceAdaptationEnabled);
			Assert.IsFalse(sps.CabacBypassAlignmentEnabled);
			Assert.IsFalse(sps.HasOtherExtensions);
			sps.EnsureSupported();
		}
	}

	[TestMethod]
	public void Sps_ConformanceWindow_ScalesByChromaSubsampling()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions
		{
			Width = 72, Height = 40, Crop = ( 1, 2, 3, 4 )
		}));
		Assert.AreEqual(2, sps.CropLeft);
		Assert.AreEqual(4, sps.CropRight);
		Assert.AreEqual(6, sps.CropTop);
		Assert.AreEqual(8, sps.CropBottom);
		Assert.AreEqual(66, sps.OutputWidth);
		Assert.AreEqual(26, sps.OutputHeight);

		var gray = Sps.Parse(SyntheticHevc.Sps(new SpsOptions
		{
			ChromaFormat = 0, Width = 72, Height = 40, Crop = ( 1, 2, 3, 4 )
		}));
		Assert.AreEqual(1, gray.CropLeft);
		Assert.AreEqual(72 - 1 - 2, gray.OutputWidth);
	}

	[TestMethod]
	public void Sps_ScalingListData_ExplicitPredictedAndDefault()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions
		{
			ScalingEnabled = true, ScalingData = true
		}));
		var lists = sps.ScalingList!;
		// explicit 4x4 list: 16, 17, 18, 19, 20, then 3 (delta wraps below zero), 22...
		Assert.AreEqual(16, lists.Lists[0][0][0]);
		Assert.AreEqual(19, lists.Lists[0][0][3]);
		Assert.AreEqual(3, lists.Lists[0][0][5]);
		Assert.AreEqual(22, lists.Lists[0][0][6]);
		Assert.AreEqual(16 + 15, lists.Lists[0][0][15]);
		// 8x8: matrix 1 is the default list, matrix 2 a copy of it
		Assert.AreEqual(115, lists.Lists[1][1][63]);
		Assert.AreSequenceEqual(lists.Lists[1][1], lists.Lists[1][2]);
		// explicit lists keep their DC value
		Assert.AreEqual(20, lists.Dc[0][0]);
		Assert.AreEqual(23, lists.Dc[0][3]);
		// 32x32: matrix 3 predicted from matrix 0
		Assert.AreSequenceEqual(lists.Lists[3][0], lists.Lists[3][3]);
		Assert.AreEqual(lists.Dc[1][0], lists.Dc[1][3]);
		Assert.IsNull(lists.Lists[3][1]);
	}

	[TestMethod]
	public void Sps_ScalingEnabledWithoutData_UsesDefaults()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions { ScalingEnabled = true }));
		var lists = sps.ScalingList!;
		Assert.AreEqual(16, lists.Lists[0][5][15]);
		Assert.AreEqual(115, lists.Lists[2][2][63]);
		Assert.AreEqual(91, lists.Lists[2][5][63]);
		Assert.AreEqual(88, lists.Lists[3][0][61]);
		Assert.AreEqual(71, lists.Lists[3][3][61]);
		Assert.AreEqual(16, lists.Dc[0][4]);
		Assert.HasCount(64, lists.Lists[1][0]);
		Assert.HasCount(16, lists.Lists[0][0]);
	}

	[TestMethod]
	public void Sps_ShortTermRefPicSets_PredictionFollowsTheSpecification()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions
		{
			ShortTermSets = true, LongTerm = true, TemporalMvp = true, Pcm = true, Sao = true
		}));
		Assert.HasCount(3, sps.ShortTermRefPicSets);
		var set0 = sps.ShortTermRefPicSets[0];
		Assert.AreSequenceEqual(new[] { -1 }, set0.DeltaPocS0);
		Assert.AreSequenceEqual<int>([2], set0.DeltaPocS1);

		// set 1 = set 0 shifted by deltaRps -1, plus the deltaRps picture itself
		var set1 = sps.ShortTermRefPicSets[1];
		Assert.AreSequenceEqual(new[] { -1, -2 }, set1.DeltaPocS0);
		Assert.AreSequenceEqual<int>([1], set1.DeltaPocS1);
		Assert.AreEqual(3, set1.NumDeltaPocs);

		var set2 = sps.ShortTermRefPicSets[2];
		Assert.AreSequenceEqual(new[] { -1, -3 }, set2.DeltaPocS0);
		Assert.AreSequenceEqual<bool>([true, false], set2.UsedS0);

		Assert.IsTrue(sps.LongTermRefPicsPresent);
		Assert.AreEqual(2, sps.NumLongTermRefPicsSps);
		Assert.IsTrue(sps.TemporalMvpEnabled);
		Assert.IsTrue(sps.PcmEnabled);
		Assert.AreEqual(8, sps.PcmBitDepthLuma);
		Assert.AreEqual(7, sps.PcmBitDepthChroma);
		Assert.AreEqual(3, sps.Log2MinPcmCbSize);
		Assert.AreEqual(4, sps.Log2MaxPcmCbSize);
		Assert.IsTrue(sps.PcmLoopFilterDisabled);
		Assert.IsTrue(sps.SaoEnabled);
	}

	[TestMethod]
	public void Sps_Unsupported_IsReportedByEnsureSupported()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { ChromaFormat = 3 })).EnsureSupported());
		Assert.ThrowsExactly<NotSupportedException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { ChromaFormat = 2 })).EnsureSupported());
		Assert.ThrowsExactly<NotSupportedException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { BitDepth = 12 })).EnsureSupported());
		Assert.ThrowsExactly<NotSupportedException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { MultilayerExtension = true }))
				.EnsureSupported());
		Sps.Parse(SyntheticHevc.Sps(new SpsOptions { BitDepth = 10, ChromaFormat = 0 }))
			.EnsureSupported();
	}

	[TestMethod]
	public void Sps_InvalidValues_Throw()
	{
		// Picture size that is not a multiple of the minimum coding block
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = 65 })));
		// Ctb of 128 samples does not exist
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Log2DiffCb = 4 })));
		// Min transform size not below min coding block
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Log2MinTb = 3 })));
		// Crop larger than the picture
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Crop = ( 40, 40, 0, 0 ) })));
		// Gigantic picture
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = 65536, Height = 65536 })));
	}

	[TestMethod]
	public void Sps_EveryTruncation_OnlyInvalidData()
	{
		var rbsp = SyntheticHevc.Sps(new SpsOptions
		{
			Vui = true, MaxSubLayersMinus1 = 2, ScalingEnabled = true, ScalingData = true,
			ShortTermSets = true, LongTerm = true, RangeExtension = true, Pcm = true
		});
		Sps.Parse(rbsp);
		for ( var length = 0; length < rbsp.Length - 4; length++ )
		{
			var cut = rbsp[..length];
			Assert.ThrowsExactly<InvalidDataException>(() => Sps.Parse(cut), $"length {length}");
		}
	}

	[TestMethod]
	public void Pps_PlainValues()
	{
		var pps = Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions
		{
			Dependent = true, OutputFlag = true, ExtraBits = 2, CuQpDelta = true,
			SliceChromaOffsets = true, DeblockingControl = true, DeblockingOverride = true
		}));
		Assert.AreEqual(2, pps.PpsId);
		Assert.AreEqual(0, pps.SpsId);
		Assert.IsTrue(pps.DependentSliceSegmentsEnabled);
		Assert.IsTrue(pps.OutputFlagPresent);
		Assert.AreEqual(2, pps.NumExtraSliceHeaderBits);
		Assert.IsTrue(pps.SignDataHidingEnabled);
		Assert.IsFalse(pps.CabacInitPresent);
		Assert.AreEqual(-3, pps.InitQpMinus26);
		Assert.IsTrue(pps.CuQpDeltaEnabled);
		Assert.AreEqual(2, pps.DiffCuQpDeltaDepth);
		Assert.AreEqual(-2, pps.CbQpOffset);
		Assert.AreEqual(3, pps.CrQpOffset);
		Assert.IsTrue(pps.SliceChromaQpOffsetsPresent);
		Assert.IsTrue(pps.DeblockingFilterControlPresent);
		Assert.IsTrue(pps.DeblockingFilterOverrideEnabled);
		Assert.IsFalse(pps.DeblockingFilterDisabled);
		Assert.AreEqual(-2, pps.BetaOffsetDiv2);
		Assert.AreEqual(4, pps.TcOffsetDiv2);
		Assert.AreEqual(3, pps.Log2ParallelMergeLevel);
		Assert.IsFalse(pps.TilesEnabled);
		Assert.AreEqual(1, pps.NumTileColumns);
		Assert.AreEqual(2, pps.Log2MaxTransformSkipSize);
	}

	[TestMethod]
	public void Pps_Tiles()
	{
		var uniform = Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions
		{
			Tiles = true, UniformTiles = true, EntropySync = true
		}));
		Assert.IsTrue(uniform.TilesEnabled);
		Assert.IsTrue(uniform.EntropyCodingSyncEnabled);
		Assert.AreEqual(3, uniform.NumTileColumns);
		Assert.AreEqual(2, uniform.NumTileRows);
		Assert.IsTrue(uniform.UniformSpacing);
		Assert.IsFalse(uniform.LoopFilterAcrossTilesEnabled);

		var explicitTiles = Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions { Tiles = true }));
		Assert.IsFalse(explicitTiles.UniformSpacing);
		Assert.AreSequenceEqual<int>([3, 4], explicitTiles.ColumnWidthsMinus1);
		Assert.AreSequenceEqual<int>([5], explicitTiles.RowHeightsMinus1);
	}

	[TestMethod]
	public void Pps_ScalingListAndRangeExtension()
	{
		var pps = Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions
		{
			ScalingData = true, RangeExtension = true, TransformSkip = true,
			LoopFilterAcrossSlices = false, HeaderExtension = true
		}));
		Assert.IsNotNull(pps.ScalingList);
		Assert.AreEqual(3, pps.ScalingList.Lists[0][0][5]);
		Assert.IsFalse(pps.LoopFilterAcrossSlicesEnabled);
		Assert.IsTrue(pps.SliceSegmentHeaderExtensionPresent);
		Assert.AreEqual(5, pps.Log2MaxTransformSkipSize);
		Assert.IsTrue(pps.CrossComponentPredictionEnabled);
		Assert.IsTrue(pps.ChromaQpOffsetListEnabled);
		Assert.AreEqual(1, pps.DiffCuChromaQpOffsetDepth);
		Assert.AreSequenceEqual<int>([2, 4], pps.CbQpOffsetList);
		Assert.AreSequenceEqual(new[] { -3, -5 }, pps.CrQpOffsetList);
		Assert.AreEqual(1, pps.Log2SaoOffsetScaleLuma);
		Assert.AreEqual(2, pps.Log2SaoOffsetScaleChroma);
		Assert.IsFalse(pps.HasOtherExtensions);
	}

	[TestMethod]
	public void Pps_EveryTruncation_OnlyInvalidData()
	{
		var rbsp = SyntheticHevc.Pps(new SyntheticHevc.PpsOptions
		{
			Tiles = true, CuQpDelta = true, DeblockingControl = true, ScalingData = true,
			RangeExtension = true, TransformSkip = true
		});
		Pps.Parse(rbsp);
		for ( var length = 0; length < rbsp.Length - 4; length++ )
		{
			var cut = rbsp[..length];
			Assert.ThrowsExactly<InvalidDataException>(() => Pps.Parse(cut), $"length {length}");
		}
	}
}
