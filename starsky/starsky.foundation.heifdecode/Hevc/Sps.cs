using System;
using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Sequence parameter set (H.265 7.3.2.2) with the values derived from it</summary>
internal sealed class Sps
{
	public int VpsId { get; private set; }
	public int MaxSubLayersMinus1 { get; private set; }
	public int ProfileIdc { get; private set; }
	public int LevelIdc { get; private set; }
	public int SpsId { get; private set; }
	public int ChromaFormatIdc { get; private set; }
	public bool SeparateColourPlane { get; private set; }

	/// <summary>Coded size; <see cref="OutputWidth" /> is after the conformance window</summary>
	public int Width { get; private set; }

	public int Height { get; private set; }

	/// <summary>Conformance window in luma samples</summary>
	public int CropLeft { get; private set; }

	public int CropRight { get; private set; }
	public int CropTop { get; private set; }
	public int CropBottom { get; private set; }

	public int BitDepthLuma { get; private set; }
	public int BitDepthChroma { get; private set; }
	public int Log2MaxPocLsb { get; private set; }
	public int Log2MinCbSize { get; private set; }
	public int Log2CtbSize { get; private set; }
	public int Log2MinTbSize { get; private set; }
	public int Log2MaxTbSize { get; private set; }
	public int MaxTransformHierarchyDepthInter { get; private set; }
	public int MaxTransformHierarchyDepthIntra { get; private set; }
	public bool ScalingListEnabled { get; private set; }

	/// <summary>Lists from the SPS, or the defaults when enabled without data; null when scaling is off</summary>
	public ScalingListData? ScalingList { get; private set; }

	public bool AmpEnabled { get; private set; }
	public bool SaoEnabled { get; private set; }
	public bool PcmEnabled { get; private set; }
	public int PcmBitDepthLuma { get; private set; }
	public int PcmBitDepthChroma { get; private set; }
	public int Log2MinPcmCbSize { get; private set; }
	public int Log2MaxPcmCbSize { get; private set; }
	public bool PcmLoopFilterDisabled { get; private set; }
	public IReadOnlyList<StRefPicSet> ShortTermRefPicSets { get; private set; } = [];
	public bool LongTermRefPicsPresent { get; private set; }
	public int NumLongTermRefPicsSps { get; private set; }
	public bool TemporalMvpEnabled { get; private set; }
	public bool StrongIntraSmoothingEnabled { get; private set; }
	public Vui? Vui { get; private set; }

	// Range extension (RExt) tools
	public bool TransformSkipRotationEnabled { get; private set; }
	public bool TransformSkipContextEnabled { get; private set; }
	public bool ImplicitRdpcmEnabled { get; private set; }
	public bool ExplicitRdpcmEnabled { get; private set; }
	public bool ExtendedPrecisionProcessing { get; private set; }
	public bool IntraSmoothingDisabled { get; private set; }
	public bool HighPrecisionOffsetsEnabled { get; private set; }
	public bool PersistentRiceAdaptationEnabled { get; private set; }
	public bool CabacBypassAlignmentEnabled { get; private set; }

	/// <summary>multilayer, 3D or screen content extension: tools this decoder does not have</summary>
	public bool HasOtherExtensions { get; private set; }

	public int ChromaArrayType => SeparateColourPlane ? 0 : ChromaFormatIdc;
	public int SubWidthC => ChromaFormatIdc is 1 or 2 ? 2 : 1;
	public int SubHeightC => ChromaFormatIdc == 1 ? 2 : 1;
	public int CtbSize => 1 << Log2CtbSize;
	public int PicWidthInCtbs => ( Width + CtbSize - 1 ) >> Log2CtbSize;
	public int PicHeightInCtbs => ( Height + CtbSize - 1 ) >> Log2CtbSize;
	public int PicSizeInCtbs => PicWidthInCtbs * PicHeightInCtbs;
	public int OutputWidth => Width - CropLeft - CropRight;
	public int OutputHeight => Height - CropTop - CropBottom;
	public int QpBdOffsetY => 6 * ( BitDepthLuma - 8 );
	public int QpBdOffsetC => 6 * ( BitDepthChroma - 8 );

	/// <summary>Throws for streams outside what this decoder implements (see the plan: still pictures, 8-10 bit, 4:0:0 and 4:2:0)</summary>
	public void EnsureSupported()
	{
		if ( SeparateColourPlane )
		{
			throw new NotSupportedException("separate_colour_plane_flag");
		}

		if ( ChromaFormatIdc is 2 or 3 )
		{
			throw new NotSupportedException($"chroma_format_idc {ChromaFormatIdc}");
		}

		if ( BitDepthLuma > 10 || BitDepthChroma > 10 )
		{
			throw new NotSupportedException($"Bit depth {BitDepthLuma}/{BitDepthChroma}");
		}

		if ( ExtendedPrecisionProcessing || CabacBypassAlignmentEnabled || HasOtherExtensions )
		{
			throw new NotSupportedException("SPS extension tools");
		}
	}

	public static Sps Parse(byte[] rbsp)
	{
		var r = new BitReader(rbsp);
		var sps = new Sps { VpsId = ( int ) r.ReadBits(4) };
		sps.MaxSubLayersMinus1 = ( int ) r.ReadBits(3);
		if ( sps.MaxSubLayersMinus1 > 6 )
		{
			throw new InvalidDataException("sps_max_sub_layers_minus1 is reserved");
		}

		r.Skip(1); // sps_temporal_id_nesting_flag
		ParseProfileTierLevel(r, sps);
		sps.SpsId = r.ReadUe(15, "sps_seq_parameter_set_id");
		sps.ChromaFormatIdc = r.ReadUe(3, "chroma_format_idc");
		if ( sps.ChromaFormatIdc == 3 )
		{
			sps.SeparateColourPlane = r.ReadFlag();
		}

		sps.Width = r.ReadUe(1 << 16, "pic_width_in_luma_samples");
		sps.Height = r.ReadUe(1 << 16, "pic_height_in_luma_samples");
		if ( sps.Width == 0 || sps.Height == 0 ||
		     ( long ) sps.Width * sps.Height > MaxPixels )
		{
			throw new InvalidDataException($"Picture size {sps.Width}x{sps.Height} is not supported");
		}

		if ( r.ReadFlag() ) // conformance_window_flag
		{
			sps.CropLeft = r.ReadUe(sps.Width, "conf_win_left_offset") * sps.SubWidthC;
			sps.CropRight = r.ReadUe(sps.Width, "conf_win_right_offset") * sps.SubWidthC;
			sps.CropTop = r.ReadUe(sps.Height, "conf_win_top_offset") * sps.SubHeightC;
			sps.CropBottom = r.ReadUe(sps.Height, "conf_win_bottom_offset") * sps.SubHeightC;
			if ( sps.CropLeft + sps.CropRight >= sps.Width ||
			     sps.CropTop + sps.CropBottom >= sps.Height )
			{
				throw new InvalidDataException("Conformance window is larger than the picture");
			}
		}

		sps.BitDepthLuma = r.ReadUe(8, "bit_depth_luma_minus8") + 8;
		sps.BitDepthChroma = r.ReadUe(8, "bit_depth_chroma_minus8") + 8;
		sps.Log2MaxPocLsb = r.ReadUe(12, "log2_max_pic_order_cnt_lsb_minus4") + 4;

		var subLayerOrderingInfoPresent = r.ReadFlag();
		for ( var i = subLayerOrderingInfoPresent ? 0 : sps.MaxSubLayersMinus1;
		     i <= sps.MaxSubLayersMinus1; i++ )
		{
			r.ReadUe(); // sps_max_dec_pic_buffering_minus1
			r.ReadUe(); // sps_max_num_reorder_pics
			r.ReadUe(); // sps_max_latency_increase_plus1
		}

		sps.Log2MinCbSize = r.ReadUe(3, "log2_min_luma_coding_block_size_minus3") + 3;
		sps.Log2CtbSize = sps.Log2MinCbSize +
		                  r.ReadUe(3, "log2_diff_max_min_luma_coding_block_size");
		sps.Log2MinTbSize = r.ReadUe(3, "log2_min_luma_transform_block_size_minus2") + 2;
		sps.Log2MaxTbSize = sps.Log2MinTbSize +
		                    r.ReadUe(3, "log2_diff_max_min_luma_transform_block_size");
		if ( sps.Log2CtbSize is < 4 or > 6 || sps.Log2MinTbSize >= sps.Log2MinCbSize ||
		     sps.Log2MaxTbSize > Math.Min(sps.Log2CtbSize, 5) )
		{
			throw new InvalidDataException("Invalid coding or transform block sizes");
		}

		if ( sps.Width % ( 1 << sps.Log2MinCbSize ) != 0 ||
		     sps.Height % ( 1 << sps.Log2MinCbSize ) != 0 )
		{
			throw new InvalidDataException("Picture size is not a multiple of the minimum coding block");
		}

		var maxDepth = sps.Log2CtbSize - sps.Log2MinTbSize;
		sps.MaxTransformHierarchyDepthInter = r.ReadUe(maxDepth, "max_transform_hierarchy_depth_inter");
		sps.MaxTransformHierarchyDepthIntra = r.ReadUe(maxDepth, "max_transform_hierarchy_depth_intra");

		sps.ScalingListEnabled = r.ReadFlag();
		if ( sps.ScalingListEnabled )
		{
			sps.ScalingList = r.ReadFlag()
				? ScalingListData.Parse(r)
				: ScalingListData.CreateDefault();
		}

		sps.AmpEnabled = r.ReadFlag();
		sps.SaoEnabled = r.ReadFlag();
		sps.PcmEnabled = r.ReadFlag();
		if ( sps.PcmEnabled )
		{
			sps.PcmBitDepthLuma = ( int ) r.ReadBits(4) + 1;
			sps.PcmBitDepthChroma = ( int ) r.ReadBits(4) + 1;
			sps.Log2MinPcmCbSize = r.ReadUe(2, "log2_min_pcm_luma_coding_block_size_minus3") + 3;
			sps.Log2MaxPcmCbSize = sps.Log2MinPcmCbSize +
			                       r.ReadUe(2, "log2_diff_max_min_pcm_luma_coding_block_size");
			sps.PcmLoopFilterDisabled = r.ReadFlag();
			if ( sps.PcmBitDepthLuma > sps.BitDepthLuma ||
			     sps.PcmBitDepthChroma > sps.BitDepthChroma ||
			     sps.Log2MaxPcmCbSize > Math.Min(sps.Log2CtbSize, 5) )
			{
				throw new InvalidDataException("Invalid PCM parameters");
			}
		}

		var numSets = r.ReadUe(64, "num_short_term_ref_pic_sets");
		var sets = new List<StRefPicSet>(numSets);
		for ( var i = 0; i < numSets; i++ )
		{
			sets.Add(StRefPicSet.Parse(r, i, sets, numSets));
		}

		sps.ShortTermRefPicSets = sets;

		sps.LongTermRefPicsPresent = r.ReadFlag();
		if ( sps.LongTermRefPicsPresent )
		{
			sps.NumLongTermRefPicsSps = r.ReadUe(32, "num_long_term_ref_pics_sps");
			for ( var i = 0; i < sps.NumLongTermRefPicsSps; i++ )
			{
				r.Skip(sps.Log2MaxPocLsb + 1); // lt_ref_pic_poc_lsb_sps, used_by_curr_pic_lt_sps_flag
			}
		}

		sps.TemporalMvpEnabled = r.ReadFlag();
		sps.StrongIntraSmoothingEnabled = r.ReadFlag();
		if ( r.ReadFlag() )
		{
			sps.Vui = Vui.Parse(r, sps.MaxSubLayersMinus1);
		}

		if ( r.ReadFlag() ) // sps_extension_present_flag
		{
			var range = r.ReadFlag();
			var multilayer = r.ReadFlag();
			var threeD = r.ReadFlag();
			var scc = r.ReadFlag();
			var other = r.ReadBits(4);
			sps.HasOtherExtensions = multilayer || threeD || scc || other != 0;
			if ( range )
			{
				sps.TransformSkipRotationEnabled = r.ReadFlag();
				sps.TransformSkipContextEnabled = r.ReadFlag();
				sps.ImplicitRdpcmEnabled = r.ReadFlag();
				sps.ExplicitRdpcmEnabled = r.ReadFlag();
				sps.ExtendedPrecisionProcessing = r.ReadFlag();
				sps.IntraSmoothingDisabled = r.ReadFlag();
				sps.HighPrecisionOffsetsEnabled = r.ReadFlag();
				sps.PersistentRiceAdaptationEnabled = r.ReadFlag();
				sps.CabacBypassAlignmentEnabled = r.ReadFlag();
			}
		}

		return sps;
	}

	private const long MaxPixels = 1L << 28;

	/// <summary>profile_tier_level(1, maxSubLayersMinus1) of 7.3.3</summary>
	private static void ParseProfileTierLevel(BitReader r, Sps sps)
	{
		r.Skip(2 + 1); // general_profile_space, general_tier_flag
		sps.ProfileIdc = ( int ) r.ReadBits(5);
		r.Skip(32 + 4 + 43 + 1); // compatibility flags, source flags, reserved/constraint flags
		sps.LevelIdc = ( int ) r.ReadBits(8);

		var profilePresent = new bool[sps.MaxSubLayersMinus1];
		var levelPresent = new bool[sps.MaxSubLayersMinus1];
		for ( var i = 0; i < sps.MaxSubLayersMinus1; i++ )
		{
			profilePresent[i] = r.ReadFlag();
			levelPresent[i] = r.ReadFlag();
		}

		if ( sps.MaxSubLayersMinus1 > 0 )
		{
			r.Skip(2 * ( 8 - sps.MaxSubLayersMinus1 )); // reserved_zero_2bits
		}

		for ( var i = 0; i < sps.MaxSubLayersMinus1; i++ )
		{
			if ( profilePresent[i] )
			{
				r.Skip(88);
			}

			if ( levelPresent[i] )
			{
				r.Skip(8);
			}
		}
	}
}
