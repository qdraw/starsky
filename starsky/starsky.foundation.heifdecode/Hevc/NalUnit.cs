using System;
using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>The 2 byte NAL unit header (H.265 7.3.1.2)</summary>
internal readonly record struct NalHeader(int Type, int LayerId, int TemporalId)
{
	public const int IdrWRadl = 19;
	public const int IdrNLp = 20;
	public const int BlaWLp = 16;
	public const int RsvIrapVcl23 = 23;
	public const int Vps = 32;
	public const int Sps = 33;
	public const int Pps = 34;

	public bool IsIrap => Type is >= BlaWLp and <= RsvIrapVcl23;
	public bool IsIdr => Type is IdrWRadl or IdrNLp;

	/// <summary>Coded slice segment of a picture: types 0..9 and 16..21 (the rest is reserved)</summary>
	public bool IsSlice => Type is <= 9 or ( >= 16 and <= 21 );

	public static NalHeader Parse(byte[] nal)
	{
		if ( nal.Length < 2 )
		{
			throw new InvalidDataException("NAL unit is shorter than its header");
		}

		if ( ( nal[0] & 0x80 ) != 0 )
		{
			throw new InvalidDataException("forbidden_zero_bit is set");
		}

		var temporalIdPlus1 = nal[1] & 7;
		if ( temporalIdPlus1 == 0 )
		{
			throw new InvalidDataException("nuh_temporal_id_plus1 is 0");
		}

		return new NalHeader(( nal[0] >> 1 ) & 0x3F, ( ( nal[0] & 1 ) << 5 ) | ( nal[1] >> 3 ),
			temporalIdPlus1 - 1);
	}
}

/// <summary>The payload of a NAL unit with the emulation prevention bytes (00 00 03) removed</summary>
/// <param name="Data">RBSP bytes, without the NAL header</param>
/// <param name="RemovedPositions">
///     For each removed 03 byte its index in the escaped payload: slice entry points count the
///     escaped bytes
/// </param>
internal sealed record Rbsp(byte[] Data, int[] RemovedPositions)
{
	/// <summary>Index in the escaped payload of the byte at <paramref name="unescaped" /> in <see cref="Data" /></summary>
	public int UnescapedToEscaped(int unescaped)
	{
		var escaped = unescaped;
		foreach ( var removed in RemovedPositions )
		{
			if ( removed > escaped )
			{
				break;
			}

			escaped++;
		}

		return escaped;
	}

	/// <summary>Inverse of <see cref="UnescapedToEscaped" /> for a position that is not an emulation prevention byte</summary>
	public int EscapedToUnescaped(int escaped)
	{
		var before = 0;
		foreach ( var removed in RemovedPositions )
		{
			if ( removed >= escaped )
			{
				break;
			}

			before++;
		}

		return escaped - before;
	}

	public static Rbsp FromNal(byte[] nal)
	{
		var output = new byte[Math.Max(0, nal.Length - 2)];
		var removed = new List<int>();
		var length = 0;
		var zeros = 0;
		for ( var i = 2; i < nal.Length; i++ )
		{
			var b = nal[i];
			if ( zeros >= 2 && b == 3 )
			{
				removed.Add(i - 2);
				zeros = 0;
				continue;
			}

			zeros = b == 0 ? zeros + 1 : 0;
			output[length++] = b;
		}

		return new Rbsp(output[..length], [.. removed]);
	}
}
