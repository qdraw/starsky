using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Builds tiny Fujifilm RAF files in memory (big endian header, little endian pixel block)</summary>
internal static class SyntheticRaf
{
	private const int MetaSize = 2048;

	public static byte[] Create(int width, int height, int bits, byte[] pixels, string model,
		byte[]? xTransLayout = null, int[]? crop = null, uint[]? grb = null, bool withMeta = true,
		uint[]? asShotGrb = null)
	{
		var headerTags = new List<byte>();
		var tagCount = 0;
		void Tag(ushort id, byte[] payload)
		{
			headerTags.AddRange([(byte) ( id >> 8 ), (byte) id, (byte) ( payload.Length >> 8 ),
				(byte) payload.Length]);
			headerTags.AddRange(payload);
			tagCount++;
		}

		static byte[] Be16(params int[] values)
		{
			var bytes = new List<byte>();
			foreach ( var v in values )
			{
				bytes.AddRange([( byte ) ( v >> 8 ), ( byte ) v]);
			}

			return bytes.ToArray();
		}

		Tag(0x100, Be16(height, width));
		if ( crop != null )
		{
			// top, left, height, width
			Tag(0x110, Be16(crop[0], crop[1]));
			Tag(0x111, Be16(crop[2], crop[3]));
		}

		if ( xTransLayout != null )
		{
			Tag(0x131, xTransLayout);
		}

		var header = new List<byte>();
		header.AddRange(BitConverter.GetBytes(tagCount).Reverse4());
		header.AddRange(headerTags);

		var meta = withMeta ? BuildMeta(width, height, bits, pixels.Length, grb, asShotGrb) : new byte[MetaSize];
		const int headerOffset = 160;
		var cfaOffset = headerOffset + header.Count;
		using var ms = new MemoryStream();
		var fixedHeader = new byte[headerOffset];
		Encoding.ASCII.GetBytes("FUJIFILMCCD-RAW 0201FF159501").CopyTo(fixedHeader, 0);
		Encoding.ASCII.GetBytes(model).CopyTo(fixedHeader, 28);
		WriteBe(fixedHeader, 84, 0); // no preview JPEG
		WriteBe(fixedHeader, 88, 0);
		WriteBe(fixedHeader, 92, headerOffset);
		WriteBe(fixedHeader, 96, ( uint ) header.Count);
		WriteBe(fixedHeader, 100, ( uint ) cfaOffset);
		WriteBe(fixedHeader, 104, ( uint ) ( MetaSize + pixels.Length ));
		ms.Write(fixedHeader);
		ms.Write(header.ToArray());
		ms.Write(meta);
		ms.Write(pixels);
		return ms.ToArray();
	}

	private static byte[] Reverse4(this byte[] bytes)
	{
		Array.Reverse(bytes);
		return bytes;
	}

	private static void WriteBe(byte[] target, int offset, uint value)
	{
		target[offset] = ( byte ) ( value >> 24 );
		target[offset + 1] = ( byte ) ( value >> 16 );
		target[offset + 2] = ( byte ) ( value >> 8 );
		target[offset + 3] = ( byte ) value;
	}

	/// <summary>"II*" TIFF whose tag 0xf000 points at an IFD that describes the pixel block</summary>
	private static byte[] BuildMeta(int width, int height, int bits, int pixelSize, uint[]? grb,
		uint[]? asShotGrb)
	{
		var meta = new byte[MetaSize];
		var w = new BinaryWriter(new MemoryStream(meta));
		w.Write(( byte ) 'I');
		w.Write(( byte ) 'I');
		w.Write(( ushort ) 42);
		w.Write(( uint ) 8);
		// IFD0: one entry, tag 0xf000 of type IFD
		w.Write(( ushort ) 1);
		w.Write(( ushort ) 0xf000);
		w.Write(( ushort ) 13);
		w.Write(( uint ) 1);
		w.Write(( uint ) 26);
		w.Write(( uint ) 0);

		var entries = new List<(ushort tag, ushort type, uint count, uint value)>
		{
			( 0xf001, 4, 1, (uint) width ),
			( 0xf002, 4, 1, (uint) height ),
			( 0xf003, 4, 1, (uint) bits ),
			( 0xf007, 4, 1, MetaSize ),
			( 0xf008, 4, 1, (uint) pixelSize ),
			( 0xf00a, 4, 1, 100 )
		};
		var blobs = new List<(ushort tag, uint[] values)>();
		if ( grb != null )
		{
			blobs.Add((0xf00d, grb));
		}

		if ( asShotGrb != null )
		{
			blobs.Add((0xf00e, asShotGrb));
		}

		var dataOffset = 26 + 2 + ( ( entries.Count + blobs.Count ) * 12 ) + 4;
		w.Write(( ushort ) ( entries.Count + blobs.Count ));
		foreach ( var (tag, type, count, value) in entries )
		{
			w.Write(tag);
			w.Write(type);
			w.Write(count);
			w.Write(value);
		}

		foreach ( var (tag, values) in blobs )
		{
			w.Write(tag);
			w.Write(( ushort ) 4);
			w.Write(( uint ) values.Length);
			w.Write(( uint ) dataOffset);
			dataOffset += values.Length * 4;
		}

		w.Write(( uint ) 0);
		foreach ( var (_, values) in blobs )
		{
			foreach ( var v in values )
			{
				w.Write(v);
			}
		}

		return meta;
	}

	public static byte[] Words(ushort[] samples)
	{
		var bytes = new byte[samples.Length * 2];
		for ( var i = 0; i < samples.Length; i++ )
		{
			bytes[i * 2] = ( byte ) samples[i];
			bytes[( i * 2 ) + 1] = ( byte ) ( samples[i] >> 8 );
		}

		return bytes;
	}

	/// <summary>12 bit samples, low bits first</summary>
	public static byte[] Packed12(ushort[] samples)
	{
		var bytes = new byte[samples.Length * 3 / 2];
		for ( var i = 0; i + 1 < samples.Length; i += 2 )
		{
			var p = i / 2 * 3;
			bytes[p] = ( byte ) samples[i];
			bytes[p + 1] = ( byte ) ( ( samples[i] >> 8 ) | ( ( samples[i + 1] & 0xf ) << 4 ) );
			bytes[p + 2] = ( byte ) ( samples[i + 1] >> 4 );
		}

		return bytes;
	}
}
