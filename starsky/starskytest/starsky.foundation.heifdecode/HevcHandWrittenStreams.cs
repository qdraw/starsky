using System.Collections.Generic;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>Hand written parameter sets, slice NAL units and pictures for the HEVC syntax tests</summary>
internal static class HevcHandWrittenStreams
{
	internal static byte[] SpsBytes(int chroma = 1, bool separateColourPlane = false, int log2DiffCb = 2,
		int log2DiffTb = 3, (int Luma, int Chroma, int Log2Min, int Diff)? pcm = null,
		bool[]? rangeFlags = null)
	{
		var w = new BitWriter();
		w.Bits(0, 4).Bits(0, 3).Flag(true);
		w.Bits(0, 2).Flag(false).Bits(4, 5);
		w.Bits(0x08000000, 32).Bits(0b1001, 4).Bits(0, 32).Bits(0, 12);
		w.Bits(93, 8);
		w.Ue(0).Ue(chroma);
		if ( chroma == 3 )
		{
			w.Flag(separateColourPlane);
		}

		w.Ue(64).Ue(64).Flag(false);
		w.Ue(0).Ue(0).Ue(4);
		w.Flag(true).Ue(4).Ue(2).Ue(0);
		w.Ue(0).Ue(log2DiffCb).Ue(0).Ue(log2DiffTb);
		w.Ue(1).Ue(2);
		w.Flag(false); // scaling list
		w.Flag(true).Flag(false); // amp, sao
		w.Flag(pcm != null);
		if ( pcm is { } p )
		{
			w.Bits(( ulong ) p.Luma, 4).Bits(( ulong ) p.Chroma, 4).Ue(p.Log2Min).Ue(p.Diff).Flag(true);
		}

		w.Ue(0); // short term sets
		w.Flag(false).Flag(false).Flag(true); // long term, temporal mvp, strong intra
		w.Flag(false); // vui
		w.Flag(rangeFlags != null);
		if ( rangeFlags != null )
		{
			w.Flag(true).Flag(false).Flag(false).Flag(false).Bits(0, 4);
			foreach ( var flag in rangeFlags )
			{
				w.Flag(flag);
			}
		}

		return w.Trailing().ToArray();
	}

	internal static byte[] PpsBytes(int id = 2, bool tiles = false, bool acrossTiles = false,
		(bool Multilayer, bool ThreeD, bool Scc, int Other)? extension = null,
		bool crossComponent = false)
	{
		var w = new BitWriter();
		w.Ue(id).Ue(0);
		w.Flag(false).Flag(false).Bits(0, 3);
		w.Flag(true).Flag(false);
		w.Ue(0).Ue(0).Se(-3);
		w.Flag(false).Flag(false);
		w.Flag(false);
		w.Se(-2).Se(3);
		w.Flag(false).Flag(false).Flag(false).Flag(false);
		w.Flag(tiles).Flag(false);
		if ( tiles )
		{
			w.Ue(2).Ue(1).Flag(true).Flag(acrossTiles);
		}

		w.Flag(true); // loop filter across slices
		w.Flag(false); // deblocking control
		w.Flag(false); // scaling list
		w.Flag(false).Ue(1).Flag(false);
		var hasExtension = extension != null || crossComponent;
		w.Flag(hasExtension);
		if ( hasExtension )
		{
			var e = extension ?? ( false, false, false, 0 );
			w.Flag(crossComponent).Flag(e.Multilayer).Flag(e.ThreeD).Flag(e.Scc).Bits(( ulong ) e.Other, 4);
			if ( crossComponent )
			{
				w.Flag(true); // cross_component_prediction_enabled_flag
				w.Flag(false); // chroma_qp_offset_list_enabled_flag
				w.Ue(0).Ue(0); // log2_sao_offset_scale_luma / chroma
			}
		}

		return w.Trailing().ToArray();
	}

	/// <summary>An I slice header of an IDR picture; <paramref name="address" /> makes it a later slice</summary>
	internal static byte[] SliceNal(int ppsId, int? address, bool across, bool tiles = false)
	{
		var w = new BitWriter();
		w.Flag(address == null).Flag(false).Ue(ppsId);
		if ( address != null )
		{
			w.Bits(( ulong ) address.Value, 2);
		}

		w.Ue(2); // I slice
		w.Flag(false).Flag(false); // sao luma, chroma
		w.Se(0); // slice_qp_delta
		w.Flag(across);
		if ( tiles )
		{
			w.Ue(0);
		}

		var rbsp = w.Trailing().ToArray();
		return SyntheticHevc.Nal(NalHeader.IdrWRadl, [.. rbsp, 0xAB, 0xCD]);
	}

	internal static SliceHeader HeaderOf(Sps sps, Pps pps, bool across, bool tiles)
	{
		var nal = SliceNal(pps.PpsId, null, across, tiles);
		return SliceHeader.Parse(Rbsp.FromNal(nal), NalHeader.Parse(nal),
			new Dictionary<int, Sps> { [sps.SpsId] = sps }, new Dictionary<int, Pps> { [pps.PpsId] = pps },
			null);
	}

	internal static HevcPicture ParsePicture(params byte[][] nals) =>
		HevcPicture.Parse(new HevcConfig(0, 0, 1, 8, 8, 4, []), SyntheticHevc.LengthPrefixed(nals));

	internal static readonly byte[] SpsNal = SyntheticHevc.Nal(NalHeader.Sps, SyntheticHevc.Sps(new SpsOptions { Sao = true }));

	internal static HevcReconstructor ReconstructorOf(Sps sps, Pps pps) =>
		new(new HevcPicture { Sps = sps, Pps = pps, Slices = [] });
}
