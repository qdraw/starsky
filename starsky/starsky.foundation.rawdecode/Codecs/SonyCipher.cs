using System;
using System.Buffers.Binary;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>Sony's stream cipher for the SR2 private IFD (encrypting equals decrypting)</summary>
internal static class SonyCipher
{
	public static void Apply(byte[] data, int offset, int length, uint key)
	{
		var pad = new uint[128];
		for ( var p = 0; p < 4; p++ )
		{
			key = ( key * 48828125u ) + 1;
			pad[p] = key;
		}

		pad[3] = ( pad[3] << 1 ) | ( ( pad[0] ^ pad[2] ) >> 31 );
		for ( var p = 4; p < 127; p++ )
		{
			pad[p] = ( ( pad[p - 4] ^ pad[p - 2] ) << 1 ) | ( ( pad[p - 3] ^ pad[p - 1] ) >> 31 );
		}

		for ( var p = 0; p < 127; p++ )
		{
			pad[p] = BinaryPrimitives.ReverseEndianness(pad[p]);
		}

		var index = 127;
		for ( var i = 0; i + 4 <= length; i += 4, index++ )
		{
			var next = pad[( index + 1 ) & 127] ^ pad[( index + 65 ) & 127];
			pad[index & 127] = next;
			var word = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + i, 4));
			BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset + i, 4), word ^ next);
		}
	}
}
