using System;
using System.Collections.Generic;
using System.IO;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Builds tiny single-strip CFA DNG files in memory (little endian)</summary>
internal static class SyntheticDng
{
	public static byte[] Create(ushort[] samples, int width, int height, int bits,
		uint compression, byte[] stripData, uint whiteLevel,
		IEnumerable<(ushort tag, ushort type, uint count, uint value)>? extra = null)
	{
		var entries = new List<(ushort tag, ushort type, uint count, uint value)>
		{
			( 256, 4, 1, (uint) width ),
			( 257, 4, 1, (uint) height ),
			( 258, 3, 1, (uint) bits ),
			( 259, 3, 1, compression ),
			( 262, 3, 1, 32803 ),
			( 273, 4, 1, 0 ), // patched below
			( 277, 3, 1, 1 ),
			( 278, 4, 1, (uint) height ),
			( 279, 4, 1, (uint) stripData.Length ),
			( 33421, 3, 2, 2 | ( 2 << 16 ) ),
			( 33422, 1, 4, 0 | ( 1 << 8 ) | ( 1 << 16 ) | ( 2 << 24 ) ), // RGGB
			( 50706, 1, 4, 1 | ( 4 << 8 ) ),
			( 50717, 4, 1, whiteLevel )
		};
		if ( extra != null )
		{
			entries.AddRange(extra);
			entries.Sort((a, b) => a.tag.CompareTo(b.tag));
		}

		var ifdSize = 2 + ( entries.Count * 12 ) + 4;
		var dataOffset = ( uint ) ( 8 + ifdSize );
		using var ms = new MemoryStream();
		using var w = new BinaryWriter(ms);
		w.Write(( byte ) 'I');
		w.Write(( byte ) 'I');
		w.Write(( ushort ) 42);
		w.Write(( uint ) 8);
		w.Write(( ushort ) entries.Count);
		foreach ( var (tag, type, count, value) in entries )
		{
			w.Write(tag);
			w.Write(type);
			w.Write(count);
			w.Write(tag == 273 ? dataOffset : value);
		}

		w.Write(( uint ) 0);
		w.Write(stripData);
		_ = samples;
		return ms.ToArray();
	}

	public static byte[] Uncompressed16(ushort[] samples, int width, int height)
	{
		var bytes = new byte[samples.Length * 2];
		for ( var i = 0; i < samples.Length; i++ )
		{
			bytes[i * 2] = ( byte ) samples[i];
			bytes[( i * 2 ) + 1] = ( byte ) ( samples[i] >> 8 );
		}

		return Create(samples, width, height, 16, 1, bytes, 65535);
	}

	/// <summary>12-bit samples packed MSB first, each row padded to a byte boundary</summary>
	public static byte[] Uncompressed12(ushort[] samples, int width, int height)
	{
		var rowBytes = ( ( width * 12 ) + 7 ) / 8;
		var bytes = new byte[rowBytes * height];
		for ( var y = 0; y < height; y++ )
		{
			var bit = 0;
			for ( var x = 0; x < width; x++ )
			{
				for ( var b = 11; b >= 0; b--, bit++ )
				{
					if ( ( ( samples[( y * width ) + x] >> b ) & 1 ) == 1 )
					{
						bytes[( y * rowBytes ) + ( bit >> 3 )] |= ( byte ) ( 0x80 >> ( bit & 7 ) );
					}
				}
			}
		}

		return Create(samples, width, height, 12, 1, bytes, 4095);
	}

	/// <summary>Lossless JPEG (SOF3, predictor 1, one component) with a fixed 4-bit code table</summary>
	public static byte[] LosslessJpeg(ushort[] samples, int width, int height, int precision,
		bool wrapInDng = true, int restartInterval = 0)
	{
		using var ms = new MemoryStream();
		ms.Write([0xFF, 0xD8]);
		// DHT: 13 symbols (categories 0..12), all of code length 4
		var counts = new byte[16];
		counts[3] = 13;
		ms.Write([0xFF, 0xC4, 0, ( byte ) ( 2 + 1 + 16 + 13 ), 0x00]);
		ms.Write(counts);
		for ( byte s = 0; s <= 12; s++ )
		{
			ms.WriteByte(s);
		}

		ms.Write([0xFF, 0xC3, 0, 11, (byte) precision, (byte) ( height >> 8 ), (byte) height,
			(byte) ( width >> 8 ), (byte) width, 1, 1, 0x11, 0]);
		if ( restartInterval > 0 )
		{
			ms.Write([0xFF, 0xDD, 0, 4, ( byte ) ( restartInterval >> 8 ), ( byte ) restartInterval]);
		}

		ms.Write([0xFF, 0xDA, 0, 8, 1, 1, 0x00, 1, 0, 0]);

		var bits = new BitWriter(ms);
		var segmentStart = 0;
		var restartNumber = 0;
		for ( var m = 0; m < samples.Length; m++ )
		{
			if ( restartInterval > 0 && m > 0 && m % restartInterval == 0 )
			{
				bits.Flush();
				ms.Write([0xFF, ( byte ) ( 0xD0 + ( restartNumber++ & 7 ) )]);
				segmentStart = m;
			}

			var x = m % width;
			int prediction;
			if ( m == segmentStart )
			{
				prediction = 1 << ( precision - 1 );
			}
			else if ( m - segmentStart < width )
			{
				prediction = samples[m - 1];
			}
			else if ( x == 0 )
			{
				prediction = samples[m - width];
			}
			else
			{
				prediction = samples[m - 1];
			}

			var diff = ( ( int ) samples[m] - prediction ) & 0xFFFF;
			if ( diff >= 32768 )
			{
				diff -= 65536;
			}

			var magnitude = Math.Abs(diff);
			var category = 0;
			while ( ( 1 << category ) <= magnitude )
			{
				category++;
			}

			bits.Write(category, 4);
			if ( category > 0 )
			{
				var value = diff < 0 ? diff + ( ( 1 << category ) - 1 ) : diff;
				bits.Write(value, category);
			}
		}

		bits.Flush();
		ms.Write([0xFF, 0xD9]);
		var jpeg = ms.ToArray();
		return wrapInDng ? Create(samples, width, height, precision, 7, jpeg, ( uint ) ( ( 1 << precision ) - 1 )) : jpeg;
	}

	private sealed class BitWriter(Stream stream)
	{
		private int _acc;
		private int _count;

		public void Write(int value, int length)
		{
			for ( var i = length - 1; i >= 0; i-- )
			{
				_acc = ( _acc << 1 ) | ( ( value >> i ) & 1 );
				if ( ++_count == 8 )
				{
					Emit();
				}
			}
		}

		public void Flush()
		{
			while ( _count != 0 )
			{
				Write(1, 1);
			}
		}

		private void Emit()
		{
			stream.WriteByte(( byte ) _acc);
			if ( _acc == 0xFF )
			{
				stream.WriteByte(0);
			}

			_acc = 0;
			_count = 0;
		}
	}
}
