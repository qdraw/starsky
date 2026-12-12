using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;
using static starskytest.starsky.foundation.heifdecode.HevcHandWrittenStreams;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class LoopFilterTest
{
	private sealed record Scene(Sps Sps, Pps Pps, HevcReconstructor R);

	private static Scene SceneOf(bool tiles, bool acrossTiles = false)
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = 104, Height = 72, Sao = true }));
		var pps = Pps.Parse(PpsBytes(tiles: tiles, acrossTiles: acrossTiles));
		var r = ReconstructorOf(sps, pps);
		Array.Fill(r.QpY, ( sbyte ) 30);
		for ( var rs = 0; rs < sps.PicSizeInCtbs; rs++ )
		{
			r.CtbSlice[rs] = HeaderOf(sps, pps, true, tiles);
			r.CtbSliceAddr[rs] = rs; // every CTB is its own slice
		}

		return new Scene(sps, pps, r);
	}

	/// <summary>Luma: columns of CTBs alternate between 40 and 60, so each CTB edge is a step of 20</summary>
	private static void FillColumns(Scene s)
	{
		var plane = s.R.Frame.Planes[0];
		var width = s.R.Frame.Widths[0];
		for ( var i = 0; i < plane.Length; i++ )
		{
			plane[i] = ( ushort ) ( 40 + ( 20 * ( ( ( i % width ) >> 5 ) % 2 ) ) );
		}
	}

	private static void MarkVerticalEdges(Scene s, params int[] x)
	{
		for ( var y4 = 0; y4 < s.Sps.Height >> 2; y4++ )
		{
			foreach ( var xx in x )
			{
				s.R.EdgeVertical[( y4 * s.R.Width4 ) + ( xx >> 2 )] = true;
			}
		}
	}

	[TestMethod]
	public void Deblocking_SliceAndTileBorders_FollowTheSwitches()
	{
		var s = SceneOf(true);
		s.R.CtbSlice[1] = HeaderOf(s.Sps, s.Pps, false, true); // no filtering across into slice 1
		FillColumns(s);
		MarkVerticalEdges(s, 32, 64, 96);
		LoopFilter.Apply(s.Sps, s.Pps, s.R);

		var row = s.R.Frame.Planes[0];
		Assert.AreEqual(40, row[31]);
		Assert.AreEqual(60, row[32]); // slice border switched off
		Assert.AreEqual(60, row[63]);
		Assert.AreEqual(40, row[64]); // tile border, not filtered across
		Assert.AreEqual(43, row[95]);
		Assert.AreEqual(57, row[96]); // slice border inside one tile is filtered
	}

	[TestMethod]
	public void Deblocking_TileBorderAllowedByPps_IsFiltered()
	{
		var s = SceneOf(true, true);
		FillColumns(s);
		MarkVerticalEdges(s, 64);
		LoopFilter.Apply(s.Sps, s.Pps, s.R);
		Assert.AreEqual(57, s.R.Frame.Planes[0][63]);
		Assert.AreEqual(43, s.R.Frame.Planes[0][64]);
	}

	[TestMethod]
	public void Deblocking_StepBeyondTenTimesTc_IsKeptAsTrueEdge()
	{
		var s = SceneOf(false);
		var plane = s.R.Frame.Planes[0];
		var width = s.R.Frame.Widths[0];
		for ( var i = 0; i < plane.Length; i++ )
		{
			plane[i] = ( ushort ) ( ( i % width ) < 8 ? 20 : 120 );
		}

		MarkVerticalEdges(s, 8);
		LoopFilter.Apply(s.Sps, s.Pps, s.R);
		Assert.AreEqual(20, plane[7]);
		Assert.AreEqual(120, plane[8]);
	}

	private static SaoParams EdgeSao()
	{
		var sao = new SaoParams();
		sao.TypeIdx[0] = SaoParams.Edge;
		sao.EoClass[0] = 0;
		sao.OffsetVal[0] = [3, 2, -2, -3];
		return sao;
	}

	private static void SetEdgeSao(Scene s)
	{
		for ( var rs = 0; rs < 4; rs++ )
		{
			s.R.CtbSao[rs] = EdgeSao();
		}
	}

	private static void FillNoise(Scene s)
	{
		var plane = s.R.Frame.Planes[0];
		for ( var i = 0; i < plane.Length; i++ )
		{
			plane[i] = ( ushort ) ( 100 + ( ( i * 7 ) % 13 ) );
		}
	}

	[TestMethod]
	public void SaoEdge_AcrossSliceBorderSwitchedOff_KeepsBorderSamples()
	{
		var s = SceneOf(true);
		s.R.CtbSlice[1] = HeaderOf(s.Sps, s.Pps, false, true);
		SetEdgeSao(s);
		FillNoise(s);
		var before = ( ushort[] ) s.R.Frame.Planes[0].Clone();
		LoopFilter.Apply(s.Sps, s.Pps, s.R);
		// samples on both sides of the border of CTB 0 and 1 stay as they are
		Assert.AreEqual(before[31], s.R.Frame.Planes[0][31]);
		Assert.AreEqual(before[32], s.R.Frame.Planes[0][32]);
	}

	[TestMethod]
	public void SaoEdge_AcrossTileBorders_FollowsThePps()
	{
		var closed = SceneOf(true);
		SetEdgeSao(closed);
		FillNoise(closed);
		var before = ( ushort[] ) closed.R.Frame.Planes[0].Clone();
		LoopFilter.Apply(closed.Sps, closed.Pps, closed.R);
		// CTB 1 and 2 are in different tiles: their border samples stay, those inside a tile do change
		Assert.AreEqual(before[63], closed.R.Frame.Planes[0][63]);
		Assert.AreEqual(before[64], closed.R.Frame.Planes[0][64]);
		var changed = false;
		for ( var i = 64; i < 96; i++ )
		{
			changed |= before[i] != closed.R.Frame.Planes[0][i];
		}

		Assert.IsTrue(changed);

		var open = SceneOf(true, true);
		SetEdgeSao(open);
		FillNoise(open);
		LoopFilter.Apply(open.Sps, open.Pps, open.R);
		Assert.IsTrue(open.R.Frame.Planes[0][63] != before[63] || open.R.Frame.Planes[0][64] != before[64]);
	}

	[TestMethod]
	public void SaoBand_SamplesOutsideTheFourBands_AreUnchanged()
	{
		var s = SceneOf(false);
		var sao = new SaoParams();
		sao.TypeIdx[0] = SaoParams.Band;
		sao.BandPosition[0] = 10;
		sao.OffsetVal[0] = [5, 5, 5, 5];
		s.R.CtbSao[0] = sao;
		s.R.Frame.Planes[0][0] = 80; // band 10
		LoopFilter.Apply(s.Sps, s.Pps, s.R);
		Assert.AreEqual(85, s.R.Frame.Planes[0][0]);
		Assert.AreEqual(0, s.R.Frame.Planes[0][1]); // band 0
	}

	[TestMethod]
	public void Sao_BypassedSamples_AreSkipped()
	{
		var s = SceneOf(false);
		var sao = new SaoParams();
		sao.TypeIdx[0] = SaoParams.Band;
		sao.BandPosition[0] = 10;
		sao.OffsetVal[0] = [5, 5, 5, 5];
		s.R.CtbSao[0] = sao;
		s.R.Frame.Planes[0][0] = 80;
		Array.Fill(s.R.Bypass, true);
		LoopFilter.Apply(s.Sps, s.Pps, s.R);
		Assert.AreEqual(80, s.R.Frame.Planes[0][0]);
	}
}
