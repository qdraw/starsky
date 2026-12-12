using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>
///     Builds tiny Nikon NEF files in memory: a single little endian IFD that is both IFD0 and
///     the raw image, an Exif IFD and a MakerNote with its own TIFF header.
/// </summary>
internal static class SyntheticNef
{
	internal sealed record Entry(ushort Tag, ushort Type, uint Count, byte[] Payload);

	private static readonly (int Length, int Symbol)[] LosslessTwelveBitCodes =
	[
		// canonical codes of the 12 bit lossless tree: symbol = bit length of the difference
		( 2, 5 ), ( 3, 4 ), ( 3, 6 ), ( 3, 3 ), ( 3, 7 ), ( 4, 2 ), ( 4, 8 ), ( 5, 1 ), ( 5, 9 ),
		( 5, 0 ), ( 6, 10 ), ( 7, 11 ), ( 7, 12 )
	];

	public static Entry Short(ushort tag, params ushort[] values) =>
		new(tag, 3, ( uint ) values.Length, values.SelectBytes(v => BitConverter.GetBytes(v)));

	public static Entry Long(ushort tag, uint value) =>
		new(tag, 4, 1, BitConverter.GetBytes(value));

	public static Entry Ascii(ushort tag, string value) =>
		new(tag, 2, ( uint ) value.Length + 1, Encoding.ASCII.GetBytes(value + "\0"));

	public static Entry Undefined(ushort tag, byte[] value) =>
		new(tag, 7, ( uint ) value.Length, value);

	public static Entry Rationals(ushort tag, params (uint num, uint den)[] values)
	{
		var bytes = new List<byte>();
		foreach ( var (num, den) in values )
		{
			bytes.AddRange(BitConverter.GetBytes(num));
			bytes.AddRange(BitConverter.GetBytes(den));
		}

		return new Entry(tag, 5, ( uint ) values.Length, bytes.ToArray());
	}

	/// <summary>Writes an IFD at the start of the result; offsets count from <paramref name="baseOffset"/></summary>
	private static byte[] BuildIfd(List<Entry> entries, int ifdOffset, int baseOffset)
	{
		entries.Sort((a, b) => a.Tag.CompareTo(b.Tag));
		var tableSize = 2 + ( entries.Count * 12 ) + 4;
		using var ms = new MemoryStream();
		using var w = new BinaryWriter(ms);
		var payloadOffset = ifdOffset + tableSize;
		var payloads = new List<byte>();
		w.Write(( ushort ) entries.Count);
		foreach ( var e in entries )
		{
			w.Write(e.Tag);
			w.Write(e.Type);
			w.Write(e.Count);
			if ( e.Payload.Length <= 4 )
			{
				var inline = new byte[4];
				e.Payload.CopyTo(inline, 0);
				w.Write(inline);
			}
			else
			{
				w.Write(( uint ) ( payloadOffset + payloads.Count - baseOffset ));
				payloads.AddRange(e.Payload);
				if ( payloads.Count % 2 == 1 )
				{
					payloads.Add(0);
				}
			}
		}

		w.Write(( uint ) 0);
		w.Write(payloads.ToArray());
		return ms.ToArray();
	}

	/// <param name="makerNoteEntries">Entries of the MakerNote IFD; null writes no MakerNote</param>
	public static byte[] Create(int width, int height, int bits, ushort compression, byte[] strip,
		string make, string model, List<Entry>? makerNoteEntries, ushort[]? cfa = null)
	{
		var stripOffset = 8;
		var afterStrip = stripOffset + strip.Length + ( strip.Length % 2 );
		var cfaBytes = cfa ?? [0, 1, 1, 2];
		var ifd0 = new List<Entry>
		{
			Long(256, (uint) width),
			Long(257, (uint) height),
			Short(258, (ushort) bits),
			Short(259, compression),
			Short(262, 32803),
			Ascii(271, make),
			Ascii(272, model),
			Long(273, (uint) stripOffset),
			Short(277, 1),
			Long(278, (uint) height),
			Long(279, (uint) strip.Length),
			new Entry(33422, 1, 4, cfaBytes.SelectBytes(v => [(byte) v])),
			Long(34665, 0) // patched once the IFD size is known
		};

		var ifd0Size = BuildIfd(ifd0, afterStrip, 0).Length;
		var exifOffset = afterStrip + ifd0Size;
		ifd0[^1] = Long(34665, ( uint ) exifOffset);
		// the Exif entry must be sorted last, which it is (34665 > 33422)
		var ifd0Bytes = BuildIfd(ifd0, afterStrip, 0);

		var exifBytes = Array.Empty<byte>();
		if ( makerNoteEntries != null )
		{
			// MakerNote: "Nikon\0", version 2.11, two unused bytes, then a TIFF header of its own
			var note = new List<byte>();
			note.AddRange(Encoding.ASCII.GetBytes("Nikon\0"));
			note.AddRange([2, 0x11, 0, 0]);
			var innerHeader = new byte[] { ( byte ) 'I', ( byte ) 'I', 42, 0, 8, 0, 0, 0 };
			note.AddRange(innerHeader);
			note.AddRange(BuildIfd(makerNoteEntries, 8, 0));
			var noteEntry = Undefined(37500, note.ToArray());
			var exif = new List<Entry> { noteEntry };
			exifBytes = BuildIfd(exif, exifOffset, 0);
		}
		else
		{
			exifBytes = BuildIfd([Short(41728, 1)], exifOffset, 0);
		}

		using var file = new MemoryStream();
		using var w = new BinaryWriter(file);
		w.Write(( byte ) 'I');
		w.Write(( byte ) 'I');
		w.Write(( ushort ) 42);
		w.Write(( uint ) afterStrip);
		w.Write(strip);
		if ( strip.Length % 2 == 1 )
		{
			w.Write(( byte ) 0);
		}

		w.Write(ifd0Bytes);
		w.Write(exifBytes);
		return file.ToArray();
	}

	/// <summary>12 bit samples packed two per three bytes, high bits first</summary>
	public static byte[] Pack12(ushort[] samples)
	{
		var bytes = new byte[samples.Length * 3 / 2];
		for ( var i = 0; i + 1 < samples.Length; i += 2 )
		{
			var p = i / 2 * 3;
			bytes[p] = ( byte ) ( samples[i] >> 4 );
			bytes[p + 1] = ( byte ) ( ( ( samples[i] & 0xf ) << 4 ) | ( samples[i + 1] >> 8 ) );
			bytes[p + 2] = ( byte ) samples[i + 1];
		}

		return bytes;
	}

	/// <summary>
	///     Encodes with the 12 bit lossless tree and the Nikon predictor scheme: the first two
	///     columns of a row continue from the row two above, the others from two columns left.
	/// </summary>
	public static byte[] EncodeLossless12(ushort[] samples, int width, int height,
		ushort[] vpredStart)
	{
		var codes = CanonicalCodes();
		var bits = new List<bool>();
		var vpred = new int[2, 2] { { vpredStart[0], vpredStart[1] }, { vpredStart[2], vpredStart[3] } };
		var hpred = new int[2];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var value = samples[( y * width ) + x];
				int diff;
				if ( x < 2 )
				{
					diff = value - vpred[y & 1, x];
					vpred[y & 1, x] = value;
					hpred[x] = value;
				}
				else
				{
					diff = value - hpred[x & 1];
					hpred[x & 1] = value;
				}

				var len = 0;
				while ( Math.Abs(diff) >> len != 0 )
				{
					len++;
				}

				var (codeLen, code) = codes[len];
				for ( var b = codeLen - 1; b >= 0; b-- )
				{
					bits.Add(( ( code >> b ) & 1 ) == 1);
				}

				var extra = diff >= 0 ? diff : diff + ( 1 << len ) - 1;
				for ( var b = len - 1; b >= 0; b-- )
				{
					bits.Add(( ( extra >> b ) & 1 ) == 1);
				}
			}
		}

		var bytes = new byte[( bits.Count + 7 ) / 8 + 8];
		for ( var i = 0; i < bits.Count; i++ )
		{
			if ( bits[i] )
			{
				bytes[i >> 3] |= ( byte ) ( 0x80 >> ( i & 7 ) );
			}
		}

		return bytes;
	}

	private static Dictionary<int, (int length, int code)> CanonicalCodes()
	{
		var result = new Dictionary<int, (int, int)>();
		var code = 0;
		var previousLength = LosslessTwelveBitCodes[0].Length;
		foreach ( var (length, symbol) in LosslessTwelveBitCodes )
		{
			code <<= length - previousLength;
			previousLength = length;
			result[symbol] = (length, code);
			code++;
		}

		return result;
	}

	private static byte[] SelectBytes<T>(this T[] values, Func<T, byte[]> convert)
	{
		var bytes = new List<byte>();
		foreach ( var value in values )
		{
			bytes.AddRange(convert(value));
		}

		return bytes.ToArray();
	}

	/// <summary>Linearization table (tag 0x96) of a lossless file: version 4630, predictors, no curve</summary>
	public static Entry LosslessLinearization(ushort[] vpred)
	{
		var bytes = new List<byte> { 0x46, 0x30 };
		foreach ( var v in vpred )
		{
			bytes.AddRange(BitConverter.GetBytes(v));
		}

		bytes.AddRange(BitConverter.GetBytes(( ushort ) 0));
		return Undefined(0x96, bytes.ToArray());
	}
}
