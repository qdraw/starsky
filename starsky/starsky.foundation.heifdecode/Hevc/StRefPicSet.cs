using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     A short-term reference picture set (7.3.7). Still pictures never use references, but the
///     syntax has to be walked exactly to find the bits behind it, and sets predict from each other.
/// </summary>
internal sealed class StRefPicSet
{
	public int[] DeltaPocS0 { get; private init; } = [];
	public bool[] UsedS0 { get; private init; } = [];
	public int[] DeltaPocS1 { get; private init; } = [];
	public bool[] UsedS1 { get; private init; } = [];

	public int NumNegativePics => DeltaPocS0.Length;
	public int NumPositivePics => DeltaPocS1.Length;
	public int NumDeltaPocs => NumNegativePics + NumPositivePics;

	/// <param name="index">stRpsIdx; equal to <paramref name="sets" />.Count for the set in a slice header</param>
	/// <param name="sets">Sets of the SPS parsed so far</param>
	public static StRefPicSet Parse(BitReader r, int index, IReadOnlyList<StRefPicSet> sets,
		int numSetsInSps)
	{
		var inter = index != 0 && r.ReadFlag();
		return inter ? ParsePredicted(r, index, sets, numSetsInSps) : ParseExplicit(r);
	}

	private static StRefPicSet ParseExplicit(BitReader r)
	{
		var negative = r.ReadUe(16, "num_negative_pics");
		var positive = r.ReadUe(16, "num_positive_pics");
		var s0 = new int[negative];
		var used0 = new bool[negative];
		var poc = 0;
		for ( var i = 0; i < negative; i++ )
		{
			poc -= r.ReadUe(32767, "delta_poc_s0_minus1") + 1;
			s0[i] = poc;
			used0[i] = r.ReadFlag();
		}

		var s1 = new int[positive];
		var used1 = new bool[positive];
		poc = 0;
		for ( var i = 0; i < positive; i++ )
		{
			poc += r.ReadUe(32767, "delta_poc_s1_minus1") + 1;
			s1[i] = poc;
			used1[i] = r.ReadFlag();
		}

		return new StRefPicSet { DeltaPocS0 = s0, UsedS0 = used0, DeltaPocS1 = s1, UsedS1 = used1 };
	}

	private static StRefPicSet ParsePredicted(BitReader r, int index,
		IReadOnlyList<StRefPicSet> sets, int numSetsInSps)
	{
		// Only a slice header set (index == number of SPS sets) may choose which set to predict from
		var deltaIdx = index == numSetsInSps ? r.ReadUe(index - 1, "delta_idx_minus1") + 1 : 1;
		var sign = r.ReadBit();
		var absDelta = r.ReadUe(32767, "abs_delta_rps_minus1") + 1;
		var deltaRps = ( 1 - ( 2 * sign ) ) * absDelta;
		var refIndex = index - deltaIdx;
		// delta_idx is capped at index, so refIndex is never negative
		if ( refIndex >= sets.Count )
		{
			throw new InvalidDataException("Reference picture set predicts from a missing set");
		}

		var reference = sets[refIndex];
		var count = reference.NumDeltaPocs;
		var usedByCurr = new bool[count + 1];
		var useDelta = new bool[count + 1];
		for ( var j = 0; j <= count; j++ )
		{
			usedByCurr[j] = r.ReadFlag();
			useDelta[j] = usedByCurr[j] || r.ReadFlag();
		}

		var derivation = new Derivation(reference, deltaRps, usedByCurr, useDelta);
		var s0 = new List<int>();
		var used0 = new List<bool>();
		var s1 = new List<int>();
		var used1 = new List<bool>();
		var negative = reference.NumNegativePics;

		// 7-61: the negative list walks the positive pictures backwards, then the new delta, then the negative ones
		derivation.Add(s0, used0, reference.DeltaPocS1, negative, true, true);
		derivation.AddSelf(s0, used0, true);
		derivation.Add(s0, used0, reference.DeltaPocS0, 0, false, true);

		// 7-62: and the mirror image for the positive list
		derivation.Add(s1, used1, reference.DeltaPocS0, 0, true, false);
		derivation.AddSelf(s1, used1, false);
		derivation.Add(s1, used1, reference.DeltaPocS1, negative, false, false);

		if ( s0.Count > 16 || s1.Count > 16 )
		{
			throw new InvalidDataException("Reference picture set has too many pictures");
		}

		return new StRefPicSet
		{
			DeltaPocS0 = [.. s0],
			UsedS0 = [.. used0],
			DeltaPocS1 = [.. s1],
			UsedS1 = [.. used1]
		};
	}

	/// <summary>Inputs of the prediction from another set (7-61 and 7-62)</summary>
	private readonly record struct Derivation(StRefPicSet Reference, int DeltaRps, bool[] UsedByCurr,
		bool[] UseDelta)
	{
		/// <param name="source">Deltas of the reference set to shift by <see cref="DeltaRps" /></param>
		/// <param name="flagOffset">Where the flags of this group start in the used/use_delta arrays</param>
		public void Add(List<int> pocs, List<bool> used, int[] source, int flagOffset, bool backwards,
			bool negative)
		{
			for ( var n = 0; n < source.Length; n++ )
			{
				var j = backwards ? source.Length - 1 - n : n;
				var poc = source[j] + DeltaRps;
				var keep = negative ? poc < 0 : poc > 0;
				if ( keep && UseDelta[flagOffset + j] )
				{
					pocs.Add(poc);
					used.Add(UsedByCurr[flagOffset + j]);
				}
			}
		}

		/// <summary>The entry for the reference picture itself, at the last flag index</summary>
		public void AddSelf(List<int> pocs, List<bool> used, bool negative)
		{
			var last = Reference.NumDeltaPocs;
			var keep = negative ? DeltaRps < 0 : DeltaRps > 0;
			if ( keep && UseDelta[last] )
			{
				pocs.Add(DeltaRps);
				used.Add(UsedByCurr[last]);
			}
		}
	}
}
