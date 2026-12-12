namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     vui_parameters() (Annex E). Almost all of it is timing and display hints that a still
///     image decoder ignores; it has to be walked because the SPS extension flags come after it.
///     Only the colour description is kept.
/// </summary>
internal sealed class Vui
{
	public bool VideoFullRange { get; private set; }
	public bool ColourDescriptionPresent { get; private set; }
	public int ColourPrimaries { get; private set; } = 2;
	public int TransferCharacteristics { get; private set; } = 2;

	/// <summary>2 = unspecified</summary>
	public int MatrixCoefficients { get; private set; } = 2;

	public static Vui Parse(BitReader r, int maxSubLayersMinus1)
	{
		var vui = new Vui();
		if ( r.ReadFlag() && r.ReadBits(8) == 255 ) // aspect_ratio_info_present_flag, EXTENDED_SAR
		{
			r.Skip(32);
		}

		if ( r.ReadFlag() ) // overscan_info_present_flag
		{
			r.Skip(1);
		}

		if ( r.ReadFlag() ) // video_signal_type_present_flag
		{
			vui.ParseVideoSignalType(r);
		}

		if ( r.ReadFlag() ) // chroma_loc_info_present_flag
		{
			r.ReadUe(5, "chroma_sample_loc_type_top_field");
			r.ReadUe(5, "chroma_sample_loc_type_bottom_field");
		}

		r.Skip(3); // neutral_chroma_indication, field_seq, frame_field_info_present
		if ( r.ReadFlag() ) // default_display_window_flag
		{
			SkipUe(r, 4);
		}

		if ( r.ReadFlag() ) // vui_timing_info_present_flag
		{
			SkipTimingInfo(r, maxSubLayersMinus1);
		}

		if ( r.ReadFlag() ) // bitstream_restriction_flag
		{
			r.Skip(3); // tiles_fixed_structure, motion_vectors_over_pic_boundaries, restricted_ref_pic_lists
			SkipUe(r, 5);
		}

		return vui;
	}

	private void ParseVideoSignalType(BitReader r)
	{
		r.Skip(3); // video_format
		VideoFullRange = r.ReadFlag();
		if ( !r.ReadFlag() )
		{
			return;
		}

		ColourDescriptionPresent = true;
		ColourPrimaries = ( int ) r.ReadBits(8);
		TransferCharacteristics = ( int ) r.ReadBits(8);
		MatrixCoefficients = ( int ) r.ReadBits(8);
	}

	private static void SkipUe(BitReader r, int count)
	{
		for ( var i = 0; i < count; i++ )
		{
			r.ReadUe();
		}
	}

	private static void SkipTimingInfo(BitReader r, int maxSubLayersMinus1)
	{
		r.Skip(64); // num_units_in_tick, time_scale
		if ( r.ReadFlag() ) // poc_proportional_to_timing_flag
		{
			r.ReadUe();
		}

		if ( r.ReadFlag() ) // vui_hrd_parameters_present_flag
		{
			SkipHrdParameters(r, true, maxSubLayersMinus1);
		}
	}

	/// <summary>hrd_parameters() of E.2.2: nothing in it matters here, only its length</summary>
	private static void SkipHrdParameters(BitReader r, bool commonInfPresent, int maxSubLayersMinus1)
	{
		var nal = false;
		var vcl = false;
		var subPic = false;
		if ( commonInfPresent )
		{
			nal = r.ReadFlag();
			vcl = r.ReadFlag();
			if ( nal || vcl )
			{
				subPic = SkipHrdCommon(r);
			}
		}

		var passes = ( nal ? 1 : 0 ) + ( vcl ? 1 : 0 );
		for ( var i = 0; i <= maxSubLayersMinus1; i++ )
		{
			SkipHrdSubLayer(r, passes, subPic);
		}
	}

	/// <returns>sub_pic_hrd_params_present_flag</returns>
	private static bool SkipHrdCommon(BitReader r)
	{
		var subPic = r.ReadFlag();
		if ( subPic )
		{
			r.Skip(8 + 5 + 1 + 5);
		}

		r.Skip(4 + 4); // bit_rate_scale, cpb_size_scale
		if ( subPic )
		{
			r.Skip(4);
		}

		r.Skip(5 + 5 + 5);
		return subPic;
	}

	private static void SkipHrdSubLayer(BitReader r, int passes, bool subPic)
	{
		var fixedGeneral = r.ReadFlag();
		var fixedWithinCvs = fixedGeneral || r.ReadFlag();
		var lowDelay = false;
		if ( fixedWithinCvs )
		{
			r.ReadUe(); // elemental_duration_in_tc_minus1
		}
		else
		{
			lowDelay = r.ReadFlag();
		}

		var cpbCount = lowDelay ? 1 : r.ReadUe(31, "cpb_cnt_minus1") + 1;
		var valuesPerCpb = subPic ? 4 : 2;
		for ( var pass = 0; pass < passes; pass++ )
		{
			for ( var c = 0; c < cpbCount; c++ )
			{
				SkipUe(r, valuesPerCpb);
				r.Skip(1); // cbr_flag
			}
		}
	}
}
