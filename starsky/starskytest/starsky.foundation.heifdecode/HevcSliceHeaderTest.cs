using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcSliceHeaderTest
{
	private static readonly byte[] SliceData = [0xAB, 0xCD, 0xEF];

	private static (Dictionary<int, Sps>, Dictionary<int, Pps>) Sets(SpsOptions? sps = null,
		SyntheticHevc.PpsOptions? pps = null)
	{
		var parsedSps = Sps.Parse(SyntheticHevc.Sps(sps ?? new SpsOptions { Sao = true }));
		var parsedPps = Pps.Parse(SyntheticHevc.Pps(pps ?? new SyntheticHevc.PpsOptions()));
		return (new Dictionary<int, Sps> { [parsedSps.SpsId] = parsedSps },
			new Dictionary<int, Pps> { [parsedPps.PpsId] = parsedPps });
	}

	private static SliceHeader Parse(byte[] rbsp, int nalType, Dictionary<int, Sps> spsById,
		Dictionary<int, Pps> ppsById, SliceHeader? previous = null)
	{
		var nal = SyntheticHevc.Nal(nalType, rbsp);
		return SliceHeader.Parse(Rbsp.FromNal(nal), NalHeader.Parse(nal), spsById, ppsById,
			previous);
	}

	/// <summary>Header bits followed by byte_alignment() and some slice data</summary>
	private static byte[] WithData(BitWriter header)
	{
		var bytes = header.Trailing().ToArray();
		return [.. bytes, .. SliceData];
	}

	[TestMethod]
	public void IdrSlice_AllToolsOn()
	{
		var (spsById, ppsById) = Sets(new SpsOptions { Sao = true },
			new SyntheticHevc.PpsOptions
			{
				OutputFlag = true,
				ExtraBits = 3,
				SliceChromaOffsets = true,
				DeblockingControl = true,
				DeblockingOverride = true,
				EntropySync = true,
				HeaderExtension = true,
				RangeExtension = true
			});
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2); // first_slice, no_output_of_prior_pics, pps id
		w.Bits(5, 3); // slice_reserved_flag x3
		w.Ue(2).Flag(false); // I slice, pic_output_flag
		w.Flag(true).Flag(false); // sao luma, chroma
		w.Se(-7).Se(4).Se(-6); // slice_qp_delta, cb, cr offsets
		w.Flag(true); // cu_chroma_qp_offset_enabled_flag (chroma qp offset lists on)
		w.Flag(true).Flag(false).Se(3).Se(-4); // deblocking override: enabled, beta 3, tc -4
		w.Flag(true); // slice_loop_filter_across_slices_enabled_flag
		w.Ue(3).Ue(11); // 3 entry points, offset_len_minus1 = 11
		w.Bits(99, 12).Bits(1000, 12).Bits(4095, 12);
		w.Ue(2).Bits(0xA5, 8).Bits(0x5A, 8); // slice_segment_header_extension
		var data = WithData(w);

		var header = Parse(data, NalHeader.IdrWRadl, spsById, ppsById);
		Assert.IsTrue(header.FirstSliceSegmentInPic);
		Assert.AreEqual(2, header.PpsId);
		Assert.AreEqual(SliceType.I, header.SliceType);
		Assert.IsFalse(header.PicOutputFlag);
		Assert.IsTrue(header.SaoLuma);
		Assert.IsFalse(header.SaoChroma);
		Assert.AreEqual(-7, header.SliceQpDelta);
		Assert.AreEqual(4, header.SliceCbQpOffset);
		Assert.AreEqual(-6, header.SliceCrQpOffset);
		Assert.IsTrue(header.CuChromaQpOffsetEnabled);
		Assert.IsFalse(header.DeblockingFilterDisabled);
		Assert.AreEqual(3, header.BetaOffsetDiv2);
		Assert.AreEqual(-4, header.TcOffsetDiv2);
		Assert.IsTrue(header.LoopFilterAcrossSlicesEnabled);
		Assert.AreSequenceEqual(new long[] { 100, 1001, 4096 }, header.EntryPointOffsets);
		Assert.AreSequenceEqual(SliceData, data[header.DataOffset..]);
		Assert.AreEqual(26 - 3 - 7, header.SliceQpY(ppsById[2]));
	}

	[TestMethod]
	public void IdrSlice_NoOptionalFields_InheritsFromPps()
	{
		var (spsById, ppsById) = Sets(new SpsOptions(), new SyntheticHevc.PpsOptions
		{
			DeblockingControl = true
		});
		var w = new BitWriter();
		w.Flag(true).Flag(true).Ue(2).Ue(2).Se(1).Flag(true); // ... slice_loop_filter_across_slices
		var data = WithData(w);

		var header = Parse(data, NalHeader.IdrNLp, spsById, ppsById);
		Assert.IsTrue(header.NoOutputOfPriorPics);
		Assert.IsTrue(header.PicOutputFlag);
		Assert.IsFalse(header.SaoLuma);
		Assert.AreEqual(-2, header.BetaOffsetDiv2);
		Assert.AreEqual(4, header.TcOffsetDiv2);
		Assert.IsFalse(header.DeblockingFilterDisabled);
		Assert.IsEmpty(header.EntryPointOffsets);
		Assert.AreSequenceEqual(SliceData, data[header.DataOffset..]);
	}

	[TestMethod]
	public void CraSlice_ExplicitReferenceSetPredictedFromSps()
	{
		var sps = new SpsOptions
		{
			ShortTermSets = true,
			LongTerm = true,
			TemporalMvp = true,
			Sao = true
		};
		var (spsById, ppsById) = Sets(sps);
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2); // CRA: first slice, no_output_of_prior_pics, pps
		w.Ue(2); // I slice
		w.Bits(77, 8); // slice_pic_order_cnt_lsb (8 bits)
		w.Flag(false); // short_term_ref_pic_set_sps_flag: set sent in the header
					   // stRpsIdx = 3 = num_short_term_ref_pic_sets: inter prediction from set 3 - 2 = 1
		w.Flag(true).Ue(1); // inter_ref_pic_set_prediction_flag, delta_idx_minus1
		w.Bit(0).Ue(1); // delta_rps_sign, abs_delta_rps_minus1: deltaRps = +2
		for ( var j = 0; j <= 3; j++ ) // set 1 has 3 delta pocs: flags 0..3
		{
			w.Flag(j % 2 == 0);
			if ( j % 2 != 0 )
			{
				w.Flag(true); // use_delta_flag
			}
		}

		// long term pictures: num_long_term_sps = 1 (lt_idx_sps with 1 bit), num_long_term_pics = 1
		w.Ue(1).Ue(1);
		w.Bit(1); // lt_idx_sps
		w.Flag(true).Ue(4); // delta_poc_msb_present_flag, delta_poc_msb_cycle_lt
		w.Bits(33, 8).Flag(true); // poc_lsb_lt, used_by_curr_pic_lt_flag
		w.Flag(false); // delta_poc_msb_present_flag
		w.Flag(true); // slice_temporal_mvp_enabled_flag
		w.Flag(true).Flag(true); // sao luma, chroma
		w.Se(5).Flag(true); // slice_qp_delta, slice_loop_filter_across_slices_enabled_flag
		var data = WithData(w);

		var header = Parse(data, 21, spsById, ppsById);
		Assert.AreEqual(77, header.PicOrderCntLsb);
		Assert.IsTrue(header.SaoLuma);
		Assert.IsTrue(header.SaoChroma);
		Assert.AreEqual(5, header.SliceQpDelta);
		Assert.AreSequenceEqual(SliceData, data[header.DataOffset..]);
	}

	[TestMethod]
	public void NonIdrSlice_ReferenceSetFromSpsByIndex()
	{
		var (spsById, ppsById) = Sets(new SpsOptions { ShortTermSets = true });
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2);
		w.Bits(10, 8);
		w.Flag(true).Bits(2, 2); // short_term_ref_pic_set_sps_flag, idx with Ceil(Log2(3)) = 2 bits
		w.Se(0).Flag(true);
		var data = WithData(w);

		var header = Parse(data, 16, spsById, ppsById);
		Assert.AreEqual(10, header.PicOrderCntLsb);
		Assert.AreSequenceEqual(SliceData, data[header.DataOffset..]);
	}

	[TestMethod]
	public void SecondSlice_HasSegmentAddress_AndDependentCopiesTheFirst()
	{
		var (spsById, ppsById) = Sets(new SpsOptions { Sao = true },
			new SyntheticHevc.PpsOptions { Dependent = true });
		// 64x64, CTB 32: four CTBs, so the address has 2 bits
		var first = new BitWriter();
		first.Flag(true).Flag(false).Ue(2).Ue(2).Flag(true).Flag(true).Se(6).Flag(false);
		var firstHeader = Parse(WithData(first), NalHeader.IdrWRadl, spsById, ppsById);
		Assert.IsFalse(firstHeader.LoopFilterAcrossSlicesEnabled);

		var dependent = new BitWriter();
		dependent.Flag(false).Flag(false).Ue(2).Flag(true).Bits(2, 2);
		var data = WithData(dependent);
		var second = Parse(data, NalHeader.IdrWRadl, spsById, ppsById, firstHeader);
		Assert.IsFalse(second.FirstSliceSegmentInPic);
		Assert.IsTrue(second.DependentSliceSegment);
		Assert.AreEqual(2, second.SegmentAddress);
		Assert.AreEqual(6, second.SliceQpDelta);
		Assert.IsTrue(second.SaoLuma);
		Assert.AreSequenceEqual(SliceData, data[second.DataOffset..]);

		var independent = new BitWriter();
		independent.Flag(false).Flag(false).Ue(2).Flag(false).Bits(3, 2).Ue(2).Flag(false)
			.Flag(false).Se(-1).Flag(false);
		var third = Parse(WithData(independent), NalHeader.IdrWRadl, spsById, ppsById, firstHeader);
		Assert.IsFalse(third.DependentSliceSegment);
		Assert.AreEqual(3, third.SegmentAddress);
		Assert.AreEqual(-1, third.SliceQpDelta);
		Assert.IsFalse(third.SaoLuma);
	}

	[TestMethod]
	public void DependentSliceWithoutPrevious_Throws()
	{
		var (spsById, ppsById) = Sets(null, new SyntheticHevc.PpsOptions { Dependent = true });
		var w = new BitWriter();
		w.Flag(false).Flag(false).Ue(2).Flag(true).Bits(1, 2);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Parse(WithData(w), NalHeader.IdrWRadl, spsById, ppsById));
	}

	[TestMethod]
	public void SliceAddressOutsidePicture_Throws()
	{
		// 96x32 with CTB 32: 3 CTBs, so the 2 bit address 3 is past the end
		var (spsById, ppsById) = Sets(new SpsOptions { Width = 96, Height = 32 });
		var w = new BitWriter();
		w.Flag(false).Flag(false).Ue(2).Bits(3, 2);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Parse(WithData(w), NalHeader.IdrWRadl, spsById, ppsById));
	}

	[TestMethod]
	public void InterSlices_NotSupported()
	{
		var (spsById, ppsById) = Sets();
		foreach ( var sliceType in new[] { 0, 1 } )
		{
			var w = new BitWriter();
			w.Flag(true).Flag(false).Ue(2).Ue(sliceType);
			Assert.ThrowsExactly<NotSupportedException>(() =>
				Parse(WithData(w), NalHeader.IdrWRadl, spsById, ppsById));
		}
	}

	[TestMethod]
	public void MissingParameterSets_Throw()
	{
		var (spsById, ppsById) = Sets();
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(5).Ue(2);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Parse(WithData(w), NalHeader.IdrWRadl, spsById, ppsById));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Parse(WithData(w), NalHeader.IdrWRadl, [], ppsById));
	}

	[TestMethod]
	public void BadByteAlignment_Throws()
	{
		var (spsById, ppsById) = Sets();
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Se(0);
		// alignment bit missing: zero bits only
		w.Zeros(7); // 9 header bits, then zeros up to the byte boundary
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Parse([.. w.ToArray(), 0x00], NalHeader.IdrWRadl, spsById, ppsById));
	}

	[TestMethod]
	public void EveryTruncation_OnlyInvalidData()
	{
		var (spsById, ppsById) = Sets(new SpsOptions { Sao = true }, new SyntheticHevc.PpsOptions
		{
			EntropySync = true,
			DeblockingControl = true,
			DeblockingOverride = true,
			HeaderExtension = true
		});
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Flag(true).Flag(true).Se(2);
		w.Flag(true).Flag(false).Se(1).Se(1).Flag(true);
		w.Ue(2).Ue(7).Bits(10, 8).Bits(20, 8).Ue(1).Bits(1, 8);
		var bytes = w.Trailing().ToArray();
		Parse(bytes, NalHeader.IdrWRadl, spsById, ppsById);

		for ( var length = 0; length < bytes.Length; length++ )
		{
			var cut = bytes[..length];
			Assert.ThrowsExactly<InvalidDataException>(() =>
				Parse(cut, NalHeader.IdrWRadl, spsById, ppsById), $"length {length}");
		}
	}

	[TestMethod]
	[DataRow(1, 0)]
	[DataRow(2, 1)]
	[DataRow(3, 2)]
	[DataRow(4, 2)]
	[DataRow(5, 3)]
	[DataRow(1024, 10)]
	[DataRow(1025, 11)]
	public void CeilLog2(int value, int expected)
	{
		Assert.AreEqual(expected, SliceHeader.CeilLog2(value));
	}
}
