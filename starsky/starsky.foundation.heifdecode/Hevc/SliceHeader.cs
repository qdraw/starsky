using System;
using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

internal enum SliceType
{
	B = 0,
	P = 1,
	I = 2
}

/// <summary>
///     slice_segment_header() of H.265 7.3.6.1 for intra slices. Inter slices (P and B) are
///     rejected with <see cref="NotSupportedException" /> after their type is known.
/// </summary>
internal sealed record SliceHeader
{
	public bool FirstSliceSegmentInPic { get; init; }
	public bool NoOutputOfPriorPics { get; init; }
	public int PpsId { get; init; }
	public bool DependentSliceSegment { get; init; }

	/// <summary>Address of the first CTB of this segment in raster scan</summary>
	public int SegmentAddress { get; init; }

	public SliceType SliceType { get; init; } = SliceType.I;
	public bool PicOutputFlag { get; init; } = true;
	public int PicOrderCntLsb { get; init; }
	public bool SaoLuma { get; init; }
	public bool SaoChroma { get; init; }
	public int SliceQpDelta { get; init; }
	public int SliceCbQpOffset { get; init; }
	public int SliceCrQpOffset { get; init; }
	public bool CuChromaQpOffsetEnabled { get; init; }
	public bool DeblockingFilterDisabled { get; init; }
	public int BetaOffsetDiv2 { get; init; }
	public int TcOffsetDiv2 { get; init; }
	public bool LoopFilterAcrossSlicesEnabled { get; init; }

	/// <summary>
	///     Sizes in bytes of the substreams in the slice data, counted over the escaped bytes
	///     (see <see cref="Rbsp.RemovedPositions" />); empty without tiles or wavefronts
	/// </summary>
	public IReadOnlyList<long> EntryPointOffsets { get; init; } = [];

	/// <summary>Index in the RBSP of the first byte of slice_segment_data()</summary>
	public int DataOffset { get; init; }

	/// <summary>SliceQpY of 7-54</summary>
	public int SliceQpY(Pps pps) => 26 + pps.InitQpMinus26 + SliceQpDelta;

	/// <param name="previous">The last independent segment of the picture, copied by dependent segments</param>
	public static SliceHeader Parse(Rbsp rbsp, NalHeader nal,
		IReadOnlyDictionary<int, Sps> spsById, IReadOnlyDictionary<int, Pps> ppsById,
		SliceHeader? previous)
	{
		var r = new BitReader(rbsp.Data);
		var first = r.ReadFlag();
		var noOutputOfPriorPics = false;
		if ( nal.IsIrap )
		{
			noOutputOfPriorPics = r.ReadFlag();
		}

		var ppsId = r.ReadUe(63, "slice_pic_parameter_set_id");
		if ( !ppsById.TryGetValue(ppsId, out var pps) )
		{
			throw new InvalidDataException($"Slice refers to missing PPS {ppsId}");
		}

		if ( !spsById.TryGetValue(pps.SpsId, out var sps) )
		{
			throw new InvalidDataException($"PPS {ppsId} refers to missing SPS {pps.SpsId}");
		}

		var (dependent, address) = ParseSegmentAddress(r, first, sps, pps);

		SliceHeader header;
		if ( dependent )
		{
			header = previous ?? throw new InvalidDataException(
				"Dependent slice segment without a slice before it");
		}
		else
		{
			header = ParseIndependent(r, nal, sps, pps) with { NoOutputOfPriorPics = noOutputOfPriorPics };
		}

		header = header with
		{
			FirstSliceSegmentInPic = first,
			PpsId = ppsId,
			DependentSliceSegment = dependent,
			SegmentAddress = address
		};

		var entryPoints = ParseEntryPoints(r, sps, pps);
		if ( pps.SliceSegmentHeaderExtensionPresent )
		{
			var length = r.ReadUe(256, "slice_segment_header_extension_length");
			r.Skip(length * 8);
		}

		SkipByteAlignment(r);

		return header with { EntryPointOffsets = entryPoints, DataOffset = r.BytePosition };
	}

	private static (bool Dependent, int Address) ParseSegmentAddress(BitReader r, bool first, Sps sps, Pps pps)
	{
		if ( first )
		{
			return (false, 0);
		}

		var dependent = pps.DependentSliceSegmentsEnabled && r.ReadFlag();
		var address = ( int ) r.ReadBits(CeilLog2(sps.PicSizeInCtbs));
		if ( address >= sps.PicSizeInCtbs )
		{
			throw new InvalidDataException("slice_segment_address is outside the picture");
		}

		return (dependent, address);
	}

	private static List<long> ParseEntryPoints(BitReader r, Sps sps, Pps pps)
	{
		var entryPoints = new List<long>();
		if ( !pps.TilesEnabled && !pps.EntropyCodingSyncEnabled )
		{
			return entryPoints;
		}

		var count = r.ReadUe(sps.PicSizeInCtbs, "num_entry_point_offsets");
		if ( count == 0 )
		{
			return entryPoints;
		}

		var length = r.ReadUe(31, "offset_len_minus1") + 1;
		for ( var i = 0; i < count; i++ )
		{
			entryPoints.Add(( long ) r.ReadBits(length) + 1);
		}

		return entryPoints;
	}

	/// <summary>byte_alignment(): a one bit, then zeros up to the next byte</summary>
	private static void SkipByteAlignment(BitReader r)
	{
		if ( !r.ReadFlag() )
		{
			throw new InvalidDataException("byte_alignment() does not start with a one bit");
		}

		while ( !r.IsByteAligned )
		{
			if ( r.ReadBit() != 0 )
			{
				throw new InvalidDataException("byte_alignment() has a one bit in its padding");
			}
		}
	}

	private static SliceHeader ParseIndependent(BitReader r, NalHeader nal, Sps sps, Pps pps)
	{
		r.Skip(pps.NumExtraSliceHeaderBits); // slice_reserved_flag
		var typeValue = r.ReadUe(2, "slice_type");
		var sliceType = ( SliceType ) typeValue;
		var picOutputFlag = !pps.OutputFlagPresent || r.ReadFlag();
		if ( sps.SeparateColourPlane )
		{
			r.Skip(2); // colour_plane_id
		}

		var pocLsb = 0;
		if ( !nal.IsIdr )
		{
			pocLsb = ( int ) r.ReadBits(sps.Log2MaxPocLsb);
			SkipReferencePictureSets(r, sps);
			if ( sps.TemporalMvpEnabled )
			{
				r.Skip(1); // slice_temporal_mvp_enabled_flag
			}
		}

		var saoLuma = false;
		var saoChroma = false;
		if ( sps.SaoEnabled )
		{
			saoLuma = r.ReadFlag();
			if ( sps.ChromaArrayType != 0 )
			{
				saoChroma = r.ReadFlag();
			}
		}

		if ( sliceType != SliceType.I )
		{
			throw new NotSupportedException($"{sliceType} slices (inter prediction)");
		}

		var qpDelta = r.ReadSe();
		var cb = 0;
		var cr = 0;
		if ( pps.SliceChromaQpOffsetsPresent )
		{
			cb = r.ReadSe(-12, 12, "slice_cb_qp_offset");
			cr = r.ReadSe(-12, 12, "slice_cr_qp_offset");
		}

		var cuChromaQpOffset = pps.ChromaQpOffsetListEnabled && r.ReadFlag();
		var (disabled, beta, tc) = ParseDeblocking(r, pps);
		var acrossSlices = pps.LoopFilterAcrossSlicesEnabled;
		if ( pps.LoopFilterAcrossSlicesEnabled && ( saoLuma || saoChroma || !disabled ) )
		{
			acrossSlices = r.ReadFlag();
		}

		return new SliceHeader
		{
			SliceType = sliceType,
			PicOutputFlag = picOutputFlag,
			PicOrderCntLsb = pocLsb,
			SaoLuma = saoLuma,
			SaoChroma = saoChroma,
			SliceQpDelta = qpDelta,
			SliceCbQpOffset = cb,
			SliceCrQpOffset = cr,
			CuChromaQpOffsetEnabled = cuChromaQpOffset,
			DeblockingFilterDisabled = disabled,
			BetaOffsetDiv2 = beta,
			TcOffsetDiv2 = tc,
			LoopFilterAcrossSlicesEnabled = acrossSlices
		};
	}

	private static (bool Disabled, int Beta, int Tc) ParseDeblocking(BitReader r, Pps pps)
	{
		var overrideFlag = pps.DeblockingFilterOverrideEnabled && r.ReadFlag();
		if ( !overrideFlag )
		{
			return (pps.DeblockingFilterDisabled, pps.BetaOffsetDiv2, pps.TcOffsetDiv2);
		}

		if ( r.ReadFlag() ) // slice_deblocking_filter_disabled_flag
		{
			return (true, pps.BetaOffsetDiv2, pps.TcOffsetDiv2);
		}

		var beta = r.ReadSe(-6, 6, "slice_beta_offset_div2");
		var tc = r.ReadSe(-6, 6, "slice_tc_offset_div2");
		return (false, beta, tc);
	}

	/// <summary>
	///     The reference picture syntax of a non-IDR slice. Intra pictures do not use the result,
	///     but the bits are in the way of everything after them.
	/// </summary>
	private static void SkipReferencePictureSets(BitReader r, Sps sps)
	{
		var numSets = sps.ShortTermRefPicSets.Count;
		if ( !r.ReadFlag() ) // short_term_ref_pic_set_sps_flag
		{
			StRefPicSet.Parse(r, numSets, sps.ShortTermRefPicSets, numSets);
		}
		else if ( numSets > 1 )
		{
			r.Skip(CeilLog2(numSets)); // short_term_ref_pic_set_idx
		}
		else if ( numSets == 0 )
		{
			throw new InvalidDataException("Slice uses an SPS reference set, but the SPS has none");
		}

		if ( !sps.LongTermRefPicsPresent )
		{
			return;
		}

		var numLongTermSps = sps.NumLongTermRefPicsSps > 0 ? r.ReadUe(sps.NumLongTermRefPicsSps, "num_long_term_sps") : 0;
		var numLongTermPics = r.ReadUe(32, "num_long_term_pics");
		for ( var i = 0; i < numLongTermSps + numLongTermPics; i++ )
		{
			if ( i < numLongTermSps )
			{
				if ( sps.NumLongTermRefPicsSps > 1 )
				{
					r.Skip(CeilLog2(sps.NumLongTermRefPicsSps)); // lt_idx_sps
				}
			}
			else
			{
				r.Skip(sps.Log2MaxPocLsb + 1); // poc_lsb_lt, used_by_curr_pic_lt_flag
			}

			if ( r.ReadFlag() ) // delta_poc_msb_present_flag
			{
				r.ReadUe(); // delta_poc_msb_cycle_lt
			}
		}
	}

	/// <summary>Ceil(Log2(value)) as used for the bit width of u(v) syntax elements</summary>
	internal static int CeilLog2(int value)
	{
		var bits = 0;
		while ( ( 1L << bits ) < value )
		{
			bits++;
		}

		return bits;
	}
}
