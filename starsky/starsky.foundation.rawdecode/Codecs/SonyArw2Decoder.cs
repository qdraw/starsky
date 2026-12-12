using System;
using System.Buffers.Binary;
using System.IO;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>
///     Sony ARW2 (compression 32767, one byte per pixel on average). Every 16 bytes hold 16 samples
///     of one row, as an 11-bit max and min, their positions, and 7-bit deltas; even and odd
///     columns of a 32-pixel span are stored in two consecutive groups. Samples go through the
///     file's tone curve.
/// </summary>
internal static class SonyArw2Decoder
{
	public static ushort[] Decode(byte[] data, int offset, int length, int width, int height,
		ushort[] curve)
	{
		if ( ( long ) width * height > length || curve.Length < 4096 )
		{
			throw new InvalidDataException("ARW2 data too short");
		}

		var result = new ushort[width * height];
		var pix = new int[16];
		for ( var row = 0; row < height; row++ )
		{
			RawDeadline.Check();
			var dp = offset + ( row * width );
			var col = 0;
			while ( col < width - 30 )
			{
				UnpackGroup(data, dp, pix);
				for ( var i = 0; i < 16; i++, col += 2 )
				{
					// Curve output is already in 14 bit units (black level 512), unlike dcraw's 12 bit scaling
					if ( col < width )
					{
						result[( row * width ) + col] = curve[pix[i] << 1];
					}
				}

				col -= ( col & 1 ) != 0 ? 1 : 31;
				dp += 16;
			}
		}

		return result;
	}

	/// <summary>16 samples: the maximum and minimum with their positions, the rest as 7 bit deltas</summary>
	private static void UnpackGroup(byte[] data, int dp, int[] pix)
	{
		var word = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(dp, 4));
		var max = ( int ) ( word & 0x7ff );
		var min = ( int ) ( ( word >> 11 ) & 0x7ff );
		var imax = ( int ) ( ( word >> 22 ) & 0x0f );
		var imin = ( int ) ( ( word >> 26 ) & 0x0f );
		var sh = 0;
		while ( sh < 4 && ( 0x80 << sh ) <= max - min )
		{
			sh++;
		}

		var bit = 30;
		for ( var i = 0; i < 16; i++ )
		{
			if ( i == imax )
			{
				pix[i] = max;
			}
			else if ( i == imin )
			{
				pix[i] = min;
			}
			else
			{
				var at = dp + ( bit >> 3 );
				var value = at + 2 <= data.Length
					? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at, 2))
					: 0;
				pix[i] = Math.Min(( ( ( value >> ( bit & 7 ) ) & 0x7f ) << sh ) + min, 0x7ff);
				bit += 7;
			}
		}
	}

	/// <summary>Builds the 4096 entry curve from the four SonyCurve values (tag 0x7010)</summary>
	public static ushort[] BuildCurve(uint[] tag)
	{
		var knots = new int[6];
		knots[5] = 4095;
		for ( var c = 0; c < 4; c++ )
		{
			knots[c + 1] = ( int ) ( ( tag[c] >> 2 ) & 0x1fff );
		}

		var curve = new ushort[0x4001];
		for ( var i = 0; i < curve.Length; i++ )
		{
			curve[i] = ( ushort ) i;
		}

		for ( var i = 0; i < 5; i++ )
		{
			for ( var j = knots[i] + 1; j <= knots[i + 1] && j < curve.Length; j++ )
			{
				curve[j] = ( ushort ) ( curve[j - 1] + ( 1 << i ) );
			}
		}

		return curve;
	}
}
