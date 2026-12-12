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
		if ( refIndex < 0 || refIndex >= sets.Count )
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
			useDelta[j] = true;
			if ( !usedByCurr[j] )
			{
				useDelta[j] = r.ReadFlag();
			}
		}

		var negative = reference.NumNegativePics;
		var positive = reference.NumPositivePics;

		var s0 = new List<int>();
		var used0 = new List<bool>();
		for ( var j = positive - 1; j >= 0; j-- )
		{
			var poc = reference.DeltaPocS1[j] + deltaRps;
			if ( poc < 0 && useDelta[negative + j] )
			{
				s0.Add(poc);
				used0.Add(usedByCurr[negative + j]);
			}
		}

		if ( deltaRps < 0 && useDelta[count] )
		{
			s0.Add(deltaRps);
			used0.Add(usedByCurr[count]);
		}

		for ( var j = 0; j < negative; j++ )
		{
			var poc = reference.DeltaPocS0[j] + deltaRps;
			if ( poc < 0 && useDelta[j] )
			{
				s0.Add(poc);
				used0.Add(usedByCurr[j]);
			}
		}

		var s1 = new List<int>();
		var used1 = new List<bool>();
		for ( var j = negative - 1; j >= 0; j-- )
		{
			var poc = reference.DeltaPocS0[j] + deltaRps;
			if ( poc > 0 && useDelta[j] )
			{
				s1.Add(poc);
				used1.Add(usedByCurr[j]);
			}
		}

		if ( deltaRps > 0 && useDelta[count] )
		{
			s1.Add(deltaRps);
			used1.Add(usedByCurr[count]);
		}

		for ( var j = 0; j < positive; j++ )
		{
			var poc = reference.DeltaPocS1[j] + deltaRps;
			if ( poc > 0 && useDelta[negative + j] )
			{
				s1.Add(poc);
				used1.Add(usedByCurr[negative + j]);
			}
		}

		if ( s0.Count > 16 || s1.Count > 16 )
		{
			throw new InvalidDataException("Reference picture set has too many pictures");
		}

		return new StRefPicSet
		{
			DeltaPocS0 = [.. s0], UsedS0 = [.. used0], DeltaPocS1 = [.. s1], UsedS1 = [.. used1]
		};
	}
}
