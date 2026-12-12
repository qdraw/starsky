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
		if ( r.ReadFlag() ) // aspect_ratio_info_present_flag
		{
			if ( r.ReadBits(8) == 255 ) // EXTENDED_SAR
			{
				r.Skip(32);
			}
		}

		if ( r.ReadFlag() ) // overscan_info_present_flag
		{
			r.Skip(1);
		}

		if ( r.ReadFlag() ) // video_signal_type_present_flag
		{
			r.Skip(3); // video_format
			vui.VideoFullRange = r.ReadFlag();
			if ( r.ReadFlag() )
			{
				vui.ColourDescriptionPresent = true;
				vui.ColourPrimaries = ( int ) r.ReadBits(8);
				vui.TransferCharacteristics = ( int ) r.ReadBits(8);
				vui.MatrixCoefficients = ( int ) r.ReadBits(8);
			}
		}

		if ( r.ReadFlag() ) // chroma_loc_info_present_flag
		{
			r.ReadUe(5, "chroma_sample_loc_type_top_field");
			r.ReadUe(5, "chroma_sample_loc_type_bottom_field");
		}

		r.Skip(3); // neutral_chroma_indication, field_seq, frame_field_info_present
		if ( r.ReadFlag() ) // default_display_window_flag
		{
			for ( var i = 0; i < 4; i++ )
			{
				r.ReadUe();
			}
		}

		if ( r.ReadFlag() ) // vui_timing_info_present_flag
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

		if ( r.ReadFlag() ) // bitstream_restriction_flag
		{
			r.Skip(3); // tiles_fixed_structure, motion_vectors_over_pic_boundaries, restricted_ref_pic_lists
			for ( var i = 0; i < 5; i++ )
			{
				r.ReadUe();
			}
		}

		return vui;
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
				subPic = r.ReadFlag();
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
			}
		}

		for ( var i = 0; i <= maxSubLayersMinus1; i++ )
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

			var cpbCount = 1;
			if ( !lowDelay )
			{
				cpbCount = r.ReadUe(31, "cpb_cnt_minus1") + 1;
			}

			for ( var pass = 0; pass < ( nal ? 1 : 0 ) + ( vcl ? 1 : 0 ); pass++ )
			{
				for ( var c = 0; c < cpbCount; c++ )
				{
					r.ReadUe();
					r.ReadUe();
					if ( subPic )
					{
						r.ReadUe();
						r.ReadUe();
					}

					r.Skip(1); // cbr_flag
				}
			}
		}
	}
}
