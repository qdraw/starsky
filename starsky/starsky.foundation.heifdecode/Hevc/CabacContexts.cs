using System;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     Context variables of I slices (initType 0): layout of the state array and the initial
///     values of H.265 Tables 9-5 to 9-37. P and B slices are not supported, so the other two
///     init types are not needed.
/// </summary>
internal static class CabacContexts
{
	public const int SaoMergeFlag = 0;
	public const int SaoTypeIdx = 1;
	public const int SplitCuFlag = 2; // 3
	public const int CuTransquantBypassFlag = 5;
	public const int PartMode = 6;
	public const int PrevIntraLumaPredFlag = 7;
	public const int IntraChromaPredMode = 8;
	public const int SplitTransformFlag = 9; // 3
	public const int CbfLuma = 12; // 2
	public const int CbfChroma = 14; // 5
	public const int CuQpDeltaAbs = 19; // 2
	public const int CuChromaQpOffsetFlag = 21;
	public const int CuChromaQpOffsetIdx = 22;
	public const int TransformSkipLuma = 23;
	public const int TransformSkipChroma = 24;
	public const int LastSigCoeffXPrefix = 25; // 18
	public const int LastSigCoeffYPrefix = 43; // 18
	public const int CodedSubBlockFlag = 61; // 4
	public const int SigCoeffFlag = 65; // 42
	public const int CoeffAbsLevelGreater1 = 107; // 24
	public const int CoeffAbsLevelGreater2 = 131; // 6
	public const int Count = 137;

	private static readonly byte[] InitValues = BuildInitValues();

	private static byte[] BuildInitValues()
	{
		byte[] last = [110, 110, 124, 125, 140, 153, 125, 127, 140, 109, 111, 143, 127, 111, 79, 108, 123, 63];
		byte[] sig =
		[
			111, 111, 125, 110, 110, 94, 124, 108, 124, 107, 125, 141, 179, 153, 125, 107, 125, 141,
			179, 153, 125, 107, 125, 141, 179, 153, 125, 140, 139, 182, 182, 152, 136, 152, 136, 153,
			136, 139, 111, 136, 139, 111
		];
		byte[] greater1 =
		[
			140, 92, 137, 138, 140, 152, 138, 139, 153, 74, 149, 92, 139, 107, 122, 152, 140, 179, 166,
			182, 140, 227, 122, 197
		];

		var values = new byte[Count];
		values[SaoMergeFlag] = 153;
		values[SaoTypeIdx] = 200;
		Set(values, SplitCuFlag, 139, 141, 157);
		values[CuTransquantBypassFlag] = 154;
		values[PartMode] = 184;
		values[PrevIntraLumaPredFlag] = 184;
		values[IntraChromaPredMode] = 63;
		Set(values, SplitTransformFlag, 153, 138, 138);
		Set(values, CbfLuma, 111, 141);
		Set(values, CbfChroma, 94, 138, 182, 154, 154);
		Set(values, CuQpDeltaAbs, 154, 154);
		values[CuChromaQpOffsetFlag] = 154;
		values[CuChromaQpOffsetIdx] = 154;
		values[TransformSkipLuma] = 139;
		values[TransformSkipChroma] = 139;
		Set(values, LastSigCoeffXPrefix, last);
		Set(values, LastSigCoeffYPrefix, last);
		Set(values, CodedSubBlockFlag, 91, 171, 134, 141);
		Set(values, SigCoeffFlag, sig);
		Set(values, CoeffAbsLevelGreater1, greater1);
		Set(values, CoeffAbsLevelGreater2, 138, 153, 136, 167, 152, 152);
		return values;
	}

	private static void Set(byte[] target, int offset, params byte[] values)
	{
		values.CopyTo(target, offset);
	}

	/// <summary>9.3.2.2: each context starts from its init value and the slice QP</summary>
	public static byte[] Initialize(int sliceQpY)
	{
		var qp = Math.Clamp(sliceQpY, 0, 51);
		var states = new byte[Count];
		for ( var i = 0; i < Count; i++ )
		{
			var initValue = InitValues[i];
			var slope = ( initValue >> 4 ) * 5 - 45;
			var offset = ( ( initValue & 15 ) << 3 ) - 16;
			var pre = Math.Clamp(( ( slope * qp ) >> 4 ) + offset, 1, 126);
			var mps = pre <= 63 ? 0 : 1;
			var pState = mps == 1 ? pre - 64 : 63 - pre;
			states[i] = ( byte ) ( ( pState << 1 ) | mps );
		}

		return states;
	}
}
