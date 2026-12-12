using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>Edge cases of slice_segment_header() parsing</summary>
[TestClass]
public sealed class SliceHeaderTest
{
	private static readonly byte[] SliceData = [0xAB, 0xCD, 0xEF];

	private static void Set(Sps sps, string name, object value)
	{
		typeof(Sps).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!
			.SetValue(sps, value);
	}

	private static (Dictionary<int, Sps>, Dictionary<int, Pps>, Sps) Sets(SpsOptions? sps = null,
		SyntheticHevc.PpsOptions? pps = null)
	{
		var parsedSps = Sps.Parse(SyntheticHevc.Sps(sps ?? new SpsOptions()));
		var parsedPps = Pps.Parse(SyntheticHevc.Pps(pps ?? new SyntheticHevc.PpsOptions()));
		return ( new Dictionary<int, Sps> { [parsedSps.SpsId] = parsedSps },
			new Dictionary<int, Pps> { [parsedPps.PpsId] = parsedPps }, parsedSps );
	}

	private static SliceHeader Parse(BitWriter header, int nalType, Dictionary<int, Sps> spsById,
		Dictionary<int, Pps> ppsById)
	{
		var rbsp = header.Trailing().ToArray();
		var nal = SyntheticHevc.Nal(nalType, [.. rbsp, .. SliceData]);
		return SliceHeader.Parse(Rbsp.FromNal(nal), NalHeader.Parse(nal), spsById, ppsById, null);
	}

	[TestMethod]
	public void SeparateColourPlane_SkipsColourPlaneId()
	{
		var (spsById, ppsById, sps) = Sets();
		Set(sps, nameof(Sps.SeparateColourPlane), true);
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Bits(1, 2).Se(3).Flag(true);
		var header = Parse(w, NalHeader.IdrWRadl, spsById, ppsById);
		Assert.AreEqual(3, header.SliceQpDelta);
	}

	[TestMethod]
	public void DeblockingOverride_SliceDisablesFilter()
	{
		var (spsById, ppsById, _) = Sets(null, new SyntheticHevc.PpsOptions
		{
			DeblockingControl = true, DeblockingOverride = true
		});
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Se(1).Flag(true).Flag(true);
		var header = Parse(w, NalHeader.IdrWRadl, spsById, ppsById);
		Assert.IsTrue(header.DeblockingFilterDisabled);
	}

	[TestMethod]
	public void SpsReferenceSet_SingleSet_NoIndexBits()
	{
		var (spsById, ppsById, sps) = Sets(new SpsOptions { ShortTermSets = true });
		Set(sps, nameof(Sps.ShortTermRefPicSets), new[] { sps.ShortTermRefPicSets[0] });
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Bits(10, 8).Flag(true).Se(0).Flag(true);
		var header = Parse(w, 16, spsById, ppsById);
		Assert.AreEqual(10, header.PicOrderCntLsb);
	}

	[TestMethod]
	public void SpsReferenceSet_NoSets_Throws()
	{
		var (spsById, ppsById, _) = Sets();
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Bits(10, 8).Flag(true).Se(0).Flag(true);
		Assert.ThrowsExactly<InvalidDataException>(() => Parse(w, 16, spsById, ppsById));
	}

	[TestMethod]
	public void LongTermPresent_WithoutSpsCandidates()
	{
		var (spsById, ppsById, sps) = Sets(new SpsOptions { LongTerm = true });
		Set(sps, nameof(Sps.NumLongTermRefPicsSps), 0);
		var w = new BitWriter();
		w.Flag(true).Flag(false).Ue(2).Ue(2).Bits(10, 8);
		w.Flag(false).Ue(0).Ue(0); // explicit empty short-term set
		w.Ue(1); // num_long_term_pics (no num_long_term_sps)
		w.Bits(3, 8).Flag(false); // poc_lsb_lt + used flag
		w.Flag(false); // delta_poc_msb_present_flag
		w.Se(2).Flag(true);
		var header = Parse(w, 16, spsById, ppsById);
		Assert.AreEqual(2, header.SliceQpDelta);
	}
}
