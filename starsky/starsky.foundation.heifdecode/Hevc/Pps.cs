namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Picture parameter set (H.265 7.3.2.3)</summary>
internal sealed class Pps
{
	public int PpsId { get; private set; }
	public int SpsId { get; private set; }
	public bool DependentSliceSegmentsEnabled { get; private set; }
	public bool OutputFlagPresent { get; private set; }
	public int NumExtraSliceHeaderBits { get; private set; }
	public bool SignDataHidingEnabled { get; private set; }
	public bool CabacInitPresent { get; private set; }
	public int NumRefIdxL0DefaultActive { get; private set; }
	public int NumRefIdxL1DefaultActive { get; private set; }
	public int InitQpMinus26 { get; private set; }
	public bool ConstrainedIntraPred { get; private set; }
	public bool TransformSkipEnabled { get; private set; }
	public bool CuQpDeltaEnabled { get; private set; }
	public int DiffCuQpDeltaDepth { get; private set; }
	public int CbQpOffset { get; private set; }
	public int CrQpOffset { get; private set; }
	public bool SliceChromaQpOffsetsPresent { get; private set; }
	public bool WeightedPred { get; private set; }
	public bool WeightedBipred { get; private set; }
	public bool TransquantBypassEnabled { get; private set; }
	public bool TilesEnabled { get; private set; }
	public bool EntropyCodingSyncEnabled { get; private set; }

	public int NumTileColumns { get; private set; } = 1;
	public int NumTileRows { get; private set; } = 1;
	public bool UniformSpacing { get; private set; } = true;

	/// <summary>Explicit tile sizes in CTBs (all but the last column/row); empty with uniform spacing</summary>
	public int[] ColumnWidthsMinus1 { get; private set; } = [];

	public int[] RowHeightsMinus1 { get; private set; } = [];
	public bool LoopFilterAcrossTilesEnabled { get; private set; } = true;
	public bool LoopFilterAcrossSlicesEnabled { get; private set; }
	public bool DeblockingFilterControlPresent { get; private set; }
	public bool DeblockingFilterOverrideEnabled { get; private set; }
	public bool DeblockingFilterDisabled { get; private set; }
	public int BetaOffsetDiv2 { get; private set; }
	public int TcOffsetDiv2 { get; private set; }

	/// <summary>Replaces the SPS lists when present</summary>
	public ScalingListData? ScalingList { get; private set; }

	public bool ListsModificationPresent { get; private set; }
	public int Log2ParallelMergeLevel { get; private set; } = 2;
	public bool SliceSegmentHeaderExtensionPresent { get; private set; }

	// Range extension
	public int Log2MaxTransformSkipSize { get; private set; } = 2;
	public bool CrossComponentPredictionEnabled { get; private set; }
	public bool ChromaQpOffsetListEnabled { get; private set; }
	public int DiffCuChromaQpOffsetDepth { get; private set; }
	public int[] CbQpOffsetList { get; private set; } = [];
	public int[] CrQpOffsetList { get; private set; } = [];
	public int Log2SaoOffsetScaleLuma { get; private set; }
	public int Log2SaoOffsetScaleChroma { get; private set; }

	/// <summary>multilayer, 3D or screen content extension: tools this decoder does not have</summary>
	public bool HasOtherExtensions { get; private set; }

	public static Pps Parse(byte[] rbsp)
	{
		var r = new BitReader(rbsp);
		var pps = new Pps
		{
			PpsId = r.ReadUe(63, "pps_pic_parameter_set_id"),
			SpsId = r.ReadUe(15, "pps_seq_parameter_set_id"),
			DependentSliceSegmentsEnabled = r.ReadFlag(),
			OutputFlagPresent = r.ReadFlag(),
			NumExtraSliceHeaderBits = ( int ) r.ReadBits(3),
			SignDataHidingEnabled = r.ReadFlag(),
			CabacInitPresent = r.ReadFlag(),
			NumRefIdxL0DefaultActive = r.ReadUe(14, "num_ref_idx_l0_default_active_minus1") + 1,
			NumRefIdxL1DefaultActive = r.ReadUe(14, "num_ref_idx_l1_default_active_minus1") + 1,
			InitQpMinus26 = r.ReadSe(-( 26 + 48 ), 25, "init_qp_minus26"),
			ConstrainedIntraPred = r.ReadFlag(),
			TransformSkipEnabled = r.ReadFlag()
		};

		pps.CuQpDeltaEnabled = r.ReadFlag();
		if ( pps.CuQpDeltaEnabled )
		{
			pps.DiffCuQpDeltaDepth = r.ReadUe(3, "diff_cu_qp_delta_depth");
		}

		pps.CbQpOffset = r.ReadSe(-12, 12, "pps_cb_qp_offset");
		pps.CrQpOffset = r.ReadSe(-12, 12, "pps_cr_qp_offset");
		pps.SliceChromaQpOffsetsPresent = r.ReadFlag();
		pps.WeightedPred = r.ReadFlag();
		pps.WeightedBipred = r.ReadFlag();
		pps.TransquantBypassEnabled = r.ReadFlag();
		pps.TilesEnabled = r.ReadFlag();
		pps.EntropyCodingSyncEnabled = r.ReadFlag();

		if ( pps.TilesEnabled )
		{
			ParseTiles(r, pps);
		}

		pps.LoopFilterAcrossSlicesEnabled = r.ReadFlag();
		pps.DeblockingFilterControlPresent = r.ReadFlag();
		if ( pps.DeblockingFilterControlPresent )
		{
			pps.DeblockingFilterOverrideEnabled = r.ReadFlag();
			pps.DeblockingFilterDisabled = r.ReadFlag();
			if ( !pps.DeblockingFilterDisabled )
			{
				pps.BetaOffsetDiv2 = r.ReadSe(-6, 6, "pps_beta_offset_div2");
				pps.TcOffsetDiv2 = r.ReadSe(-6, 6, "pps_tc_offset_div2");
			}
		}

		if ( r.ReadFlag() ) // pps_scaling_list_data_present_flag
		{
			pps.ScalingList = ScalingListData.Parse(r);
		}

		pps.ListsModificationPresent = r.ReadFlag();
		pps.Log2ParallelMergeLevel = r.ReadUe(4, "log2_parallel_merge_level_minus2") + 2;
		pps.SliceSegmentHeaderExtensionPresent = r.ReadFlag();

		if ( r.ReadFlag() ) // pps_extension_present_flag
		{
			var range = r.ReadFlag();
			var multilayer = r.ReadFlag();
			var threeD = r.ReadFlag();
			var scc = r.ReadFlag();
			var other = r.ReadBits(4);
			pps.HasOtherExtensions = multilayer || threeD || scc || other != 0;
			if ( range )
			{
				ParseRangeExtension(r, pps);
			}
		}

		return pps;
	}

	private static void ParseTiles(BitReader r, Pps pps)
	{
		pps.NumTileColumns = r.ReadUe(63, "num_tile_columns_minus1") + 1;
		pps.NumTileRows = r.ReadUe(63, "num_tile_rows_minus1") + 1;
		pps.UniformSpacing = r.ReadFlag();
		if ( !pps.UniformSpacing )
		{
			pps.ColumnWidthsMinus1 = new int[pps.NumTileColumns - 1];
			for ( var i = 0; i < pps.ColumnWidthsMinus1.Length; i++ )
			{
				pps.ColumnWidthsMinus1[i] = r.ReadUe(1 << 12, "column_width_minus1");
			}

			pps.RowHeightsMinus1 = new int[pps.NumTileRows - 1];
			for ( var i = 0; i < pps.RowHeightsMinus1.Length; i++ )
			{
				pps.RowHeightsMinus1[i] = r.ReadUe(1 << 12, "row_height_minus1");
			}
		}

		pps.LoopFilterAcrossTilesEnabled = r.ReadFlag();
	}

	private static void ParseRangeExtension(BitReader r, Pps pps)
	{
		if ( pps.TransformSkipEnabled )
		{
			pps.Log2MaxTransformSkipSize = r.ReadUe(3, "log2_max_transform_skip_block_size_minus2") + 2;
		}

		pps.CrossComponentPredictionEnabled = r.ReadFlag();
		pps.ChromaQpOffsetListEnabled = r.ReadFlag();
		if ( pps.ChromaQpOffsetListEnabled )
		{
			pps.DiffCuChromaQpOffsetDepth = r.ReadUe(3, "diff_cu_chroma_qp_offset_depth");
			var length = r.ReadUe(5, "chroma_qp_offset_list_len_minus1") + 1;
			pps.CbQpOffsetList = new int[length];
			pps.CrQpOffsetList = new int[length];
			for ( var i = 0; i < length; i++ )
			{
				pps.CbQpOffsetList[i] = r.ReadSe(-12, 12, "cb_qp_offset_list");
				pps.CrQpOffsetList[i] = r.ReadSe(-12, 12, "cr_qp_offset_list");
			}
		}

		pps.Log2SaoOffsetScaleLuma = r.ReadUe(6, "log2_sao_offset_scale_luma");
		pps.Log2SaoOffsetScaleChroma = r.ReadUe(6, "log2_sao_offset_scale_chroma");
	}
}
