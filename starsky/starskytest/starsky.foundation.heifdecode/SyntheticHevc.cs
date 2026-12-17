using System;
using System.Collections.Generic;
using System.Linq;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>MSB first bit writer with Exp-Golomb codes, for building parameter sets and slice headers by hand</summary>
internal sealed class BitWriter
{
	private readonly List<byte> _bytes = [];
	private int _current;
	private int _count;

	public BitWriter Bit(int value)
	{
		_current = ( _current << 1 ) | ( value & 1 );
		if ( ++_count == 8 )
		{
			_bytes.Add(( byte ) _current);
			_current = 0;
			_count = 0;
		}

		return this;
	}

	public BitWriter Flag(bool value) => Bit(value ? 1 : 0);

	public BitWriter Bits(ulong value, int count)
	{
		for ( var i = count - 1; i >= 0; i-- )
		{
			Bit(( int ) ( ( value >> i ) & 1 ));
		}

		return this;
	}

	public BitWriter Zeros(int count) => Bits(0, count);

	public BitWriter Ue(int value)
	{
		var plusOne = ( ulong ) value + 1;
		var length = 63 - System.Numerics.BitOperations.LeadingZeroCount(plusOne);
		return Zeros(length).Bits(plusOne, length + 1);
	}

	public BitWriter Se(int value) => Ue(value > 0 ? ( 2 * value ) - 1 : -2 * value);

	/// <summary>rbsp_trailing_bits() or byte_alignment(): a one bit and zeros up to the byte boundary</summary>
	public BitWriter Trailing()
	{
		Bit(1);
		while ( _count != 0 )
		{
			Bit(0);
		}

		return this;
	}

	public byte[] ToArray()
	{
		if ( _count != 0 )
		{
			throw new InvalidOperationException("Not byte aligned");
		}

		return [.. _bytes];
	}
}

internal sealed record SpsOptions
{
	public int ChromaFormat { get; init; } = 1;
	public int Width { get; init; } = 64;
	public int Height { get; init; } = 64;
	public int BitDepth { get; init; } = 8;
	public (int Left, int Right, int Top, int Bottom)? Crop { get; init; }
	public int MaxSubLayersMinus1 { get; init; }
	public int Log2MinCb { get; init; } = 3;
	public int Log2DiffCb { get; init; } = 2;
	public int Log2MinTb { get; init; } = 2;
	public int Log2DiffTb { get; init; } = 3;
	public bool Vui { get; init; }
	public bool ScalingEnabled { get; init; }
	public bool ScalingData { get; init; }
	public bool Sao { get; init; }
	public bool Pcm { get; init; }
	public bool RangeExtension { get; init; }
	public bool MultilayerExtension { get; init; }
	public bool ShortTermSets { get; init; }
	public bool LongTerm { get; init; }
	public bool TemporalMvp { get; init; }
	public int Log2MaxPocLsb { get; init; } = 8;
}

/// <summary>Writes the syntax of H.265 parameter sets from the specification, independent of the parser</summary>
internal static class SyntheticHevc
{
	public static byte[] Nal(int type, byte[] rbsp, int layerId = 0, int temporalIdPlus1 = 1)
	{
		var nal = new List<byte>
		{
			( byte ) ( ( type << 1 ) | ( layerId >> 5 ) ),
			( byte ) ( ( ( layerId & 31 ) << 3 ) | temporalIdPlus1 )
		};
		var zeros = 0;
		foreach ( var b in rbsp )
		{
			if ( zeros >= 2 && b <= 3 )
			{
				nal.Add(3);
				zeros = 0;
			}

			nal.Add(b);
			zeros = b == 0 ? zeros + 1 : 0;
		}

		return [.. nal];
	}

	public static byte[] Sps(SpsOptions o)
	{
		var w = new BitWriter();
		w.Bits(0, 4).Bits(( ulong ) o.MaxSubLayersMinus1, 3).Flag(true);
		WriteProfileTierLevel(w, o.MaxSubLayersMinus1);
		w.Ue(0); // sps_seq_parameter_set_id
		w.Ue(o.ChromaFormat);
		if ( o.ChromaFormat == 3 )
		{
			w.Flag(false);
		}

		w.Ue(o.Width).Ue(o.Height);
		w.Flag(o.Crop != null);
		if ( o.Crop is { } c )
		{
			w.Ue(c.Left).Ue(c.Right).Ue(c.Top).Ue(c.Bottom);
		}

		w.Ue(o.BitDepth - 8).Ue(o.BitDepth - 8);
		w.Ue(o.Log2MaxPocLsb - 4);
		w.Flag(true); // sps_sub_layer_ordering_info_present_flag
		for ( var i = 0; i <= o.MaxSubLayersMinus1; i++ )
		{
			w.Ue(4).Ue(2).Ue(0);
		}

		w.Ue(o.Log2MinCb - 3).Ue(o.Log2DiffCb).Ue(o.Log2MinTb - 2).Ue(o.Log2DiffTb);
		w.Ue(1).Ue(2); // max_transform_hierarchy_depth_inter / intra
		w.Flag(o.ScalingEnabled);
		if ( o.ScalingEnabled )
		{
			w.Flag(o.ScalingData);
			if ( o.ScalingData )
			{
				WriteScalingListData(w);
			}
		}

		w.Flag(true); // amp_enabled_flag
		w.Flag(o.Sao);
		w.Flag(o.Pcm);
		if ( o.Pcm )
		{
			w.Bits(7, 4).Bits(6, 4).Ue(0).Ue(1).Flag(true);
		}

		if ( o.ShortTermSets )
		{
			w.Ue(3);
			// set 0: one negative, one positive picture
			w.Ue(1).Ue(1).Ue(0).Flag(true).Ue(1).Flag(true);
			// set 1: predicted from set 0 with deltaRps = -1
			w.Flag(true).Bit(1).Ue(0);
			for ( var j = 0; j <= 2; j++ )
			{
				w.Flag(true);
			}

			// set 2: explicit, two negative pictures
			w.Flag(false).Ue(2).Ue(0).Ue(0).Flag(true).Ue(1).Flag(false);
		}
		else
		{
			w.Ue(0);
		}

		w.Flag(o.LongTerm);
		if ( o.LongTerm )
		{
			w.Ue(2);
			w.Bits(5, o.Log2MaxPocLsb).Flag(true);
			w.Bits(9, o.Log2MaxPocLsb).Flag(false);
		}

		w.Flag(o.TemporalMvp);
		w.Flag(true); // strong_intra_smoothing_enabled_flag
		w.Flag(o.Vui);
		if ( o.Vui )
		{
			WriteVui(w, o.MaxSubLayersMinus1);
		}

		var extension = o.RangeExtension || o.MultilayerExtension;
		w.Flag(extension);
		if ( extension )
		{
			w.Flag(o.RangeExtension).Flag(o.MultilayerExtension).Flag(false).Flag(false).Bits(0, 4);
			if ( o.RangeExtension )
			{
				// rotation, context, implicit rdpcm, explicit rdpcm, extended precision,
				// intra smoothing disabled, high precision offsets, persistent rice, bypass alignment
				w.Flag(true).Flag(false).Flag(true).Flag(false).Flag(false).Flag(true).Flag(false)
					.Flag(true).Flag(false);
			}

			if ( o.MultilayerExtension )
			{
				w.Flag(true);
			}
		}

		return w.Trailing().ToArray();
	}

	private static void WriteProfileTierLevel(BitWriter w, int maxSubLayersMinus1)
	{
		w.Bits(0, 2).Flag(false).Bits(4, 5);
		w.Bits(0x08000000, 32).Bits(0b1001, 4).Bits(0, 32).Bits(0, 12);
		w.Bits(93, 8);
		for ( var i = 0; i < maxSubLayersMinus1; i++ )
		{
			w.Flag(i % 2 == 0).Flag(true);
		}

		if ( maxSubLayersMinus1 > 0 )
		{
			for ( var i = maxSubLayersMinus1; i < 8; i++ )
			{
				w.Bits(0, 2);
			}
		}

		for ( var i = 0; i < maxSubLayersMinus1; i++ )
		{
			if ( i % 2 == 0 )
			{
				w.Bits(0, 32).Bits(0, 32).Bits(0, 24);
			}

			w.Bits(60, 8);
		}
	}

	/// <summary>Explicit lists for every matrix except a few that are predicted</summary>
	public static void WriteScalingListData(BitWriter w)
	{
		for ( var sizeId = 0; sizeId < 4; sizeId++ )
		{
			var step = sizeId == 3 ? 3 : 1;
			for ( var matrixId = 0; matrixId < 6; matrixId += step )
			{
				if ( matrixId == 1 && sizeId == 1 )
				{
					w.Flag(false).Ue(0); // default list
				}
				else if ( matrixId == 2 && sizeId == 1 )
				{
					w.Flag(false).Ue(1); // copy of matrix 1
				}
				else if ( sizeId == 3 && matrixId == 3 )
				{
					w.Flag(false).Ue(1); // copy of matrix 0 of 32x32 (delta 1 steps back by 3)
				}
				else
				{
					w.Flag(true);
					var count = Math.Min(64, 1 << ( 4 + ( sizeId << 1 ) ));
					var next = 8;
					if ( sizeId > 1 )
					{
						w.Se(( 20 + matrixId ) - 8);
						next = 20 + matrixId;
					}

					for ( var i = 0; i < count; i++ )
					{
						// values 16, 17, 18... wrapped through the +256 modulo for one entry
						var value = i == 5 ? 3 : 16 + i;
						var delta = value - next;
						if ( delta > 127 )
						{
							delta -= 256;
						}
						else if ( delta < -128 )
						{
							delta += 256;
						}

						w.Se(delta);
						next = value;
					}
				}
			}
		}
	}

	private static void WriteVui(BitWriter w, int maxSubLayersMinus1)
	{
		w.Flag(true).Bits(255, 8).Bits(4, 16).Bits(3, 16); // aspect ratio: extended SAR
		w.Flag(true).Flag(true); // overscan
		w.Flag(true).Bits(5, 3).Flag(true).Flag(true).Bits(1, 8).Bits(13, 8).Bits(6, 8);
		w.Flag(true).Ue(1).Ue(2); // chroma location
		w.Flag(false).Flag(false).Flag(false);
		w.Flag(true).Ue(0).Ue(1).Ue(2).Ue(3); // default display window
		w.Flag(true).Bits(1001, 32).Bits(60000, 32); // timing
		w.Flag(true).Ue(0); // poc_proportional_to_timing_flag, num_ticks_poc_diff_one_minus1
		w.Flag(true); // vui_hrd_parameters_present_flag
		WriteHrd(w, maxSubLayersMinus1);
		w.Flag(true).Flag(false).Flag(true).Flag(false).Ue(1).Ue(2).Ue(3).Ue(4).Ue(5);
	}

	private static void WriteHrd(BitWriter w, int maxSubLayersMinus1)
	{
		w.Flag(true).Flag(true); // nal and vcl hrd parameters present
		w.Flag(true); // sub_pic_hrd_params_present_flag
		w.Bits(7, 8).Bits(3, 5).Flag(true).Bits(9, 5);
		w.Bits(4, 4).Bits(5, 4).Bits(6, 4);
		w.Bits(7, 5).Bits(8, 5).Bits(9, 5);
		for ( var i = 0; i <= maxSubLayersMinus1; i++ )
		{
			// Alternate the three ways the fixed_pic_rate / low_delay flags can be combined
			var cpbCount = 1;
			switch ( i % 3 )
			{
				case 0:
					w.Flag(true); // fixed_pic_rate_general_flag: within_cvs inferred 1
					w.Ue(5); // elemental_duration_in_tc_minus1
					cpbCount = 2;
					w.Ue(cpbCount - 1);
					break;
				case 1:
					w.Flag(false).Flag(false); // general 0, within_cvs 0
					w.Flag(true); // low_delay_hrd_flag: cpb_cnt_minus1 not sent
					break;
				default:
					w.Flag(false).Flag(true).Ue(2); // general 0, within_cvs 1, duration
					cpbCount = 3;
					w.Ue(cpbCount - 1);
					break;
			}

			for ( var pass = 0; pass < 2; pass++ ) // nal then vcl
			{
				for ( var c = 0; c < cpbCount; c++ )
				{
					w.Ue(100).Ue(200).Ue(300).Ue(400).Flag(c % 2 == 0);
				}
			}
		}
	}

	public sealed record PpsOptions
	{
		public bool Dependent { get; init; }
		public bool OutputFlag { get; init; }
		public int ExtraBits { get; init; }
		public bool CuQpDelta { get; init; }
		public bool SliceChromaOffsets { get; init; }
		public bool Tiles { get; init; }
		public bool UniformTiles { get; init; }
		public bool EntropySync { get; init; }
		public bool LoopFilterAcrossSlices { get; init; } = true;
		public bool DeblockingControl { get; init; }
		public bool DeblockingOverride { get; init; }
		public bool ScalingData { get; init; }
		public bool RangeExtension { get; init; }
		public bool TransformSkip { get; init; }
		public bool HeaderExtension { get; init; }
		public int InitQpMinus26 { get; init; } = -3;
	}

	public static byte[] Pps(PpsOptions o)
	{
		var w = new BitWriter();
		w.Ue(2).Ue(0); // pps id 2, sps id 0
		w.Flag(o.Dependent).Flag(o.OutputFlag).Bits(( ulong ) o.ExtraBits, 3);
		w.Flag(true).Flag(false); // sign data hiding, cabac_init_present
		w.Ue(0).Ue(0).Se(o.InitQpMinus26);
		w.Flag(false).Flag(o.TransformSkip);
		w.Flag(o.CuQpDelta);
		if ( o.CuQpDelta )
		{
			w.Ue(2);
		}

		w.Se(-2).Se(3);
		w.Flag(o.SliceChromaOffsets).Flag(false).Flag(false).Flag(false);
		w.Flag(o.Tiles).Flag(o.EntropySync);
		if ( o.Tiles )
		{
			w.Ue(2).Ue(1); // 3 columns, 2 rows
			w.Flag(o.UniformTiles);
			if ( !o.UniformTiles )
			{
				w.Ue(3).Ue(4); // widths of the first two columns
				w.Ue(5); // height of the first row
			}

			w.Flag(false); // loop_filter_across_tiles_enabled_flag
		}

		w.Flag(o.LoopFilterAcrossSlices);
		w.Flag(o.DeblockingControl);
		if ( o.DeblockingControl )
		{
			w.Flag(o.DeblockingOverride).Flag(false).Se(-2).Se(4);
		}

		w.Flag(o.ScalingData);
		if ( o.ScalingData )
		{
			WriteScalingListData(w);
		}

		w.Flag(false).Ue(1).Flag(o.HeaderExtension); // lists_modification, merge level, header ext
		w.Flag(o.RangeExtension);
		if ( o.RangeExtension )
		{
			w.Flag(true).Flag(false).Flag(false).Flag(false).Bits(0, 4);
			if ( o.TransformSkip )
			{
				w.Ue(3);
			}

			w.Flag(true); // cross_component_prediction_enabled_flag
			w.Flag(true); // chroma_qp_offset_list_enabled_flag
			w.Ue(1).Ue(1); // diff_cu_chroma_qp_offset_depth, chroma_qp_offset_list_len_minus1
			w.Se(2).Se(-3).Se(4).Se(-5);
			w.Ue(1).Ue(2); // log2_sao_offset_scale_luma / chroma
		}

		return w.Trailing().ToArray();
	}

	/// <summary>Annex B byte stream to the length prefixed form of a HEIF item (4 byte lengths)</summary>
	public static List<byte[]> SplitAnnexB(byte[] stream)
	{
		var starts = new List<int>();
		for ( var i = 0; i + 2 < stream.Length; i++ )
		{
			if ( stream[i] == 0 && stream[i + 1] == 0 && stream[i + 2] == 1 )
			{
				starts.Add(i + 3);
				i += 2;
			}
		}

		var nals = new List<byte[]>();
		for ( var s = 0; s < starts.Count; s++ )
		{
			var end = s + 1 < starts.Count ? starts[s + 1] - 3 : stream.Length;
			while ( end > starts[s] && stream[end - 1] == 0 )
			{
				end--;
			}

			nals.Add(stream[starts[s]..end]);
		}

		return nals;
	}

	public static byte[] LengthPrefixed(IEnumerable<byte[]> nals) =>
		[.. nals.SelectMany(n => new byte[] { 0, 0, ( byte ) ( n.Length >> 8 ), ( byte ) n.Length }.Concat(n))];
}
