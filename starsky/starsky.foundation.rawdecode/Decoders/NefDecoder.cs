using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Nikon NEF/NRW: uncompressed, packed 12 bit and the Huffman coded "NEF compressed" variants
///     (lossy type 1/2, lossless, 12 and 14 bit). TicoRAW ("High Efficiency") is not supported.
/// </summary>
internal static class NefDecoder
{
	private const ushort TagMakerNote = 37500;
	private const ushort TagExifIfd = 34665;
	private const ushort TagCfaPattern = 33422;
	private const ushort NikonWhiteBalance = 0x000c;
	private const ushort NikonColorBalance = 0x0097;
	private const ushort NikonBlackLevel = 0x003d;
	private const ushort NikonLinearization = 0x0096;
	// Older bodies (D1X, D100, D2H ...) keep the same block under this tag
	private const ushort NikonLinearizationOld = 0x008c;

	/// <summary>
	///     Huffman tables: 16 code counts (lengths 1..16) followed by the symbols. A symbol
	///     is (extra bits shifted away &lt;&lt; 4) | length of the difference.
	///     Lists that are shorter than the counts imply are padded with symbol 0.
	/// </summary>
	private static readonly byte[][] Trees =
	[
		// 12 bit lossy
		[
			0, 1, 5, 1, 1, 1, 1, 1, 1, 2, 0, 0, 0, 0, 0, 0,
			5, 4, 3, 6, 2, 7, 1, 0, 8, 9, 11, 10, 12
		],
		// 12 bit lossy, after the split row
		[
			0, 1, 5, 1, 1, 1, 1, 1, 1, 2, 0, 0, 0, 0, 0, 0,
			0x39, 0x5a, 0x38, 0x27, 0x16, 5, 4, 3, 2, 1, 0, 11, 12, 12
		],
		// 12 bit lossless
		[
			0, 1, 4, 2, 3, 1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0,
			5, 4, 6, 3, 7, 2, 8, 1, 9, 0, 10, 11, 12
		],
		// 14 bit lossy
		[
			0, 1, 4, 3, 1, 1, 1, 1, 1, 2, 0, 0, 0, 0, 0, 0,
			5, 6, 4, 7, 8, 3, 9, 2, 1, 0, 10, 11, 12, 13, 14
		],
		// 14 bit lossy, after the split row
		[
			0, 1, 5, 1, 1, 1, 1, 1, 1, 1, 2, 0, 0, 0, 0, 0,
			8, 0x5c, 0x4b, 0x3a, 0x29, 7, 6, 5, 4, 3, 2, 1, 0, 13, 14
		],
		// 14 bit lossless
		[
			0, 1, 4, 2, 2, 3, 1, 2, 0, 0, 0, 0, 0, 0, 0, 0,
			7, 6, 8, 5, 9, 4, 10, 3, 11, 12, 2, 0, 1, 13, 14
		]
	];

	/// <summary>
	///     Sensor margins that the cameras do not describe themselves: (left, top, width, height)
	///     of the active area. Sizes match what other raw converters report for these bodies.
	/// </summary>
	private static readonly Dictionary<string, (int Left, int Top, int Width, int Height)> Margins =
		new(StringComparer.OrdinalIgnoreCase)
		{
			["NIKON 1 S2"] = ( 0, 0, 4608, 3078 ),
			["NIKON 1 V1"] = ( 0, 0, 3904, 2604 ),
			["NIKON D2Hs"] = ( 6, 0, 2482, 1648 ),
			["NIKON D3100"] = ( 0, 0, 4644, 3084 ),
			["NIKON D50"] = ( 0, 0, 3039, 2014 ),
			["NIKON D90"] = ( 0, 0, 4310, 2868 )
		};

	/// <summary>Bodies that do not store a black level (value in 12 bit units, as other converters use)</summary>
	private static readonly Dictionary<string, double> FallbackBlack =
		new(StringComparer.OrdinalIgnoreCase) { ["COOLPIX P340"] = 200 };

	/// <summary>
	///     Red and blue gains for bodies whose white balance block is encrypted (needs Nikon's
	///     serial number based key tables). Taken from the as-shot values of the sample file,
	///     so only a rough daylight default.
	/// </summary>
	private static readonly Dictionary<string, (double Red, double Blue)> FallbackGains =
		new(StringComparer.OrdinalIgnoreCase) { ["NIKON D50"] = ( 2.1016, 1.4805 ) };

	public static bool IsNef(byte[] data)
	{
		try
		{
			var tiff = new TiffReader(data);
			var ifds = tiff.ReadAllIfds();
			return ifds.Count > 0 && ( ifds[0].Ascii(271)?.StartsWith("NIKON",
				StringComparison.OrdinalIgnoreCase) ?? false );
		}
		catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
		{
			return false;
		}
	}

	public static RawImage Decode(byte[] data)
	{
		var tiff = new TiffReader(data);
		var ifds = tiff.ReadAllIfds();
		var raw = ifds.Where(i => i.UInt(262, 0) == 32803)
						  .OrderByDescending(i => (long) i.UInt(256, 0) * i.UInt(257, 0))
						  .FirstOrDefault() ??
					  throw new NotSupportedException("No CFA image in Nikon file");
		var width = (int) raw.UInt(256, 0);
		var height = (int) raw.UInt(257, 0);
		RawLimits.CheckImage(width, height, 1, tiff.Data.Length);

		var bits = (int) raw.UInt(258, 12);
		var maker = ReadMakerNote(tiff, ifds[0]);
		var compression = raw.UInt(259, 1);

		ushort[] mosaic;
		double white;
		switch ( compression )
		{
			case 1:
				mosaic = DngDecoder.Unpack(tiff, raw, width, height, bits);
				white = ( 1 << bits ) - 1;
				break;
			case 34713:
				( mosaic, white ) = DecodeCompressed(tiff, raw, maker, width, height, bits);
				break;
			default:
				throw new NotSupportedException($"Unsupported Nikon compression {compression}");
		}

		var cfa = ReadCfa(raw);
		var blackValue = 0.0;
		if ( maker?.UInts(NikonBlackLevel) is { Length: >= 4 } bl && bits <= 14 )
		{
			// The camera stores the level in 14 bit units
			blackValue = ( bl[0] + bl[1] + bl[2] + bl[3] ) / 4.0 / ( 1 << ( 14 - bits ) );
		}

		var model = ifds[0].Ascii(272) ?? string.Empty;
		if ( blackValue == 0 && FallbackBlack.TryGetValue(model.Trim(), out var fallback) )
		{
			blackValue = fallback;
		}

		if ( Margins.TryGetValue(model.Trim(), out var m ) &&
			 MosaicCrop.IsSmallerWindow(m.Left, m.Top, m.Width, m.Height, width, height) )
		{
			( mosaic, cfa ) = MosaicCrop.Crop(mosaic, width, cfa, m.Left, m.Top, m.Width, m.Height);
			( width, height ) = ( m.Width, m.Height );
		}

		return new RawImage
		{
			Make = ifds[0].Ascii(271) ?? "NIKON",
			Model = model,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = [blackValue, blackValue, blackValue, blackValue],
			WhiteLevel = white,
			AsShotNeutral = ReadNeutral(maker) ?? ( FallbackGains.TryGetValue(model.Trim(), out var g )
				? [1 / g.Red, 1, 1 / g.Blue]
				: null ),
			Orientation = (int) Math.Clamp(ifds[0].UInt(274, 1), 1, 8)
		};
	}

	private static ( ushort[] mosaic, double white ) DecodeCompressed(TiffReader tiff, TiffIfd raw,
		MakerNoteData? maker, int width, int height, int bits)
	{
		var offset = (long) raw.UInt(273, 0);
		var length = (long) raw.UInt(279, 0);
		if ( offset <= 0 || offset + length > tiff.Data.Length )
		{
			throw new InvalidDataException("Nikon strip outside file");
		}

		// Packed 12 bit rows, no entropy coding (Coolpix NRW)
		if ( length == (long) width * height * bits / 8 && bits == 12 )
		{
			return ( UnpackPacked12(tiff.Data, (int) offset, width, height), ( 1 << bits ) - 1 );
		}

		var entry = bits is 12 or 14 ? FindLinearization(maker) : null;
		if ( maker == null || entry is null )
		{
			throw new NotSupportedException(
				"This Nikon compression is not supported (High Efficiency / TicoRAW)");
		}

		return DecodeHuffman(new Strip(tiff.Data, (int) offset, (int) length), width, height, bits,
			maker, entry.Value);
	}

	private static TiffEntry? FindLinearization(MakerNoteData? maker)
	{
		if ( maker == null )
		{
			return null;
		}

		if ( maker.Entries.TryGetValue(NikonLinearization, out var entry ) ||
			 maker.Entries.TryGetValue(NikonLinearizationOld, out entry ) )
		{
			return entry;
		}

		return null;
	}

	/// <summary>Two samples in three bytes, high bits first</summary>
	private static ushort[] UnpackPacked12(byte[] data, int offset, int width, int height)
	{
		var mosaic = new ushort[width * height];
		var p = offset;
		for ( var i = 0; i + 1 < mosaic.Length; i += 2, p += 3 )
		{
			mosaic[i] = (ushort) ( ( data[p] << 4 ) | ( data[p + 1] >> 4 ) );
			mosaic[i + 1] = (ushort) ( ( ( data[p + 1] & 0xf ) << 8 ) | data[p + 2] );
		}

		return mosaic;
	}

	private readonly record struct Strip(byte[] Data, int Offset, int Length);

	/// <summary>The curve that maps the decoded values to linear ones, and where its use changes</summary>
	private sealed record Linearization(int[] Curve, int Max, int Split, int Version, int[,] VPred);

	private static Linearization ReadLinearization(MakerNoteData maker, TiffEntry entry, int bits)
	{
		var md = maker.Reader.Data;
		if ( entry.DataOffset + 12 > md.Length )
		{
			throw new InvalidDataException("Nikon linearization table outside file");
		}

		var (meta, ver0, ver1) = LocateCurveBlock(md, (int) entry.DataOffset);
		var vpred = ReadVPred(maker, meta);

		var max = ( 1 << bits ) & 0x7fff;
		int csize = maker.Reader.U16(meta + 10);
		var step = csize > 1 ? max / ( csize - 1 ) : 0;
		var curve = Enumerable.Range(0, 0x10000).ToArray();

		var (split, scaledMax) = ReadSplitAndScaleMax(maker, meta, ver0, ver1, max, md.Length);
		max = FillCurve(maker, meta, ver0, ver1, csize, step, scaledMax, curve);
		max = TrimCurveEnd(curve, max);

		return new Linearization(curve, max, split, ver0, vpred);
	}

	private static int[,] ReadVPred(MakerNoteData maker, int meta)
	{
		var vpred = new int[2, 2];
		for ( var i = 0; i < 4; i++ )
		{
			vpred[i / 2, i % 2] = maker.Reader.U16(meta + 2 + ( i * 2 ));
		}

		return vpred;
	}

	/// <summary>The split row, and the maximum scaled down to the curve's range for 0x40 files</summary>
	private static (int split, int max) ReadSplitAndScaleMax(MakerNoteData maker, int meta, int ver0,
		int ver1, int max, int dataLength)
	{
		if ( ver0 != 0x44 || ver1 is not ( 0x20 or 0x40 ) )
		{
			return (0, max);
		}

		if ( meta + 564 > dataLength )
		{
			throw new InvalidDataException("Nikon curve outside file");
		}

		// The split row is stored whether or not the curve itself is interpolated
		var split = maker.Reader.U16(meta + 562);
		if ( ver1 == 0x40 )
		{
			max /= 4;
		}

		return (split, max);
	}

	private static int FillCurve(MakerNoteData maker, int meta, int ver0, int ver1, int csize,
		int step, int max, int[] curve)
	{
		if ( ver0 == 0x44 && ( ver1 == 0x20 || ( ver1 == 0x40 && step > 3 ) ) && step > 0 )
		{
			// 0x40 files store knots at a quarter of the spacing
			ReadInterpolatedCurve(maker, meta, csize, ver1 == 0x40 ? step / 4 : step, max, curve);
		}
		else if ( ver0 != 0x46 && csize <= 0x4001 )
		{
			ReadPlainCurve(maker, meta, csize, curve);
			max = csize;
		}

		return max;
	}

	/// <summary>Shrinks the maximum over values that map to the same output at the top of the curve</summary>
	private static int TrimCurveEnd(int[] curve, int max)
	{
		while ( max > 2 && curve[max - 2] == curve[max - 1] )
		{
			max--;
		}

		return max;
	}

	/// <summary>Version bytes and the position of the block (some bodies put it 2110 bytes further on)</summary>
	private static (int meta, int ver0, int ver1) LocateCurveBlock(byte[] md, int meta)
	{
		int ver0 = md[meta], ver1 = md[meta + 1];
		if ( ver0 == 0x49 || ver1 == 0x58 )
		{
			meta += 2110;
			if ( meta + 12 > md.Length )
			{
				throw new InvalidDataException("Nikon linearization table outside file");
			}
		}
		else if ( ver0 is not ( 0x44 or 0x46 ) )
		{
			throw new NotSupportedException($"Nikon linearization version {ver0:X2}{ver1:X2}");
		}

		return ( meta, ver0, ver1 );
	}

	/// <summary>Knots every <paramref name="step" /> values, linearly interpolated</summary>
	private static void ReadInterpolatedCurve(MakerNoteData maker, int meta, int csize, int step,
		int max, int[] curve)
	{
		var md = maker.Reader.Data;
		if ( meta + 12 + ( csize * 2 ) > md.Length || meta + 564 > md.Length )
		{
			throw new InvalidDataException("Nikon curve outside file");
		}

		for ( var i = 0; i < csize; i++ )
		{
			curve[i * step] = maker.Reader.U16(meta + 12 + ( i * 2 ));
		}

		for ( var i = 0; i < max; i++ )
		{
			var lo = i - ( i % step );
			var hi = Math.Min(lo + step, curve.Length - 1);
			curve[i] = ( ( curve[lo] * ( step - ( i % step ) ) ) + ( curve[hi] * ( i % step ) ) ) /
					   step;
		}

	}

	private static void ReadPlainCurve(MakerNoteData maker, int meta, int csize, int[] curve)
	{
		if ( meta + 12 + ( csize * 2 ) > maker.Reader.Data.Length )
		{
			throw new InvalidDataException("Nikon curve outside file");
		}

		for ( var i = 0; i < csize; i++ )
		{
			curve[i] = maker.Reader.U16(meta + 12 + ( i * 2 ));
		}
	}

	private static ( ushort[] mosaic, double white ) DecodeHuffman(Strip strip, int width,
		int height, int bits, MakerNoteData maker, TiffEntry entry)
	{
		var lin = ReadLinearization(maker, entry, bits);
		var curve = lin.Curve;
		var max = lin.Max;
		var vpred = lin.VPred;
		var tree = ( lin.Version == 0x46 ? 2 : 0 ) + ( bits == 14 ? 3 : 0 );
		var huff = new HuffmanTable(Trees[tree]);
		var reader = new BitReader(strip.Data, strip.Offset, strip.Length);
		var mosaic = new ushort[width * height];
		var hpred = new int[2];
		for ( var row = 0; row < height; row++ )
		{
			RawDeadline.Check();
			if ( lin.Split != 0 && row == lin.Split )
			{
				huff = new HuffmanTable(Trees[tree + 1]);
				max += 32;
			}

			for ( var col = 0; col < width; col++ )
			{
				var diff = ReadDifference(huff, reader);
				if ( col < 2 )
				{
					vpred[row & 1, col] = ( vpred[row & 1, col] + diff ) & 0xffff;
					hpred[col] = vpred[row & 1, col];
				}
				else
				{
					hpred[col & 1] += diff;
				}

				mosaic[( row * width ) + col] = (ushort) curve[Math.Clamp((int) (short) hpred[col & 1], 0,
					0x3fff)];
			}

			if ( reader.Overrun )
			{
				throw new InvalidDataException("Nikon data ended early");
			}
		}

		var white = lin.Version == 0x46 ? ( 1 << bits ) - 1 : curve[Math.Max(0, max - 1)];
		return ( mosaic, white );
	}

	private static int ReadDifference(HuffmanTable huff, BitReader reader)
	{
		var sym = huff.ReadSymbol(reader);
		var len = sym & 15;
		var shl = sym >> 4;
		if ( len == 0 )
		{
			return 0;
		}

		var extra = reader.Bits(Math.Max(0, len - shl));
		var diff = ( ( ( extra << 1 ) + 1 ) << shl ) >> 1;
		if ( ( diff & ( 1 << ( len - 1 ) ) ) == 0 )
		{
			diff -= ( 1 << len ) - Convert.ToInt32(shl == 0);
		}

		return diff;
	}

	private static byte[] ReadCfa(TiffIfd raw)
	{
		var pattern = raw.UInts(TagCfaPattern);
		if ( pattern is { Length: 4 } && pattern.All(v => v <= 2) )
		{
			return pattern.Select(v => (byte) v).ToArray();
		}

		return [0, 1, 1, 2];
	}

	private static double[]? ReadNeutral(MakerNoteData? maker)
	{
		if ( maker == null )
		{
			return null;
		}

		// Four rationals: red, blue, green, green
		if ( maker.Ifd.Doubles(NikonWhiteBalance) is { Length: >= 3 } wb && wb[0] > 0 &&
			 wb[1] > 0 && wb[2] > 0 )
		{
			return [wb[2] / wb[0], 1, wb[2] / wb[1]];
		}

		// Older bodies (D50): ColorBalance version 0100, RGGB levels at byte 72 of the payload
		if ( maker.Entries.TryGetValue(NikonColorBalance, out var cb ) && cb.Count >= 80 &&
			 cb.DataOffset + 80 <= maker.Reader.Data.Length &&
			 maker.Reader.Data[cb.DataOffset] == (byte) '0' &&
			 maker.Reader.Data[cb.DataOffset + 1] == (byte) '1' &&
			 maker.Reader.Data[cb.DataOffset + 2] == (byte) '0' &&
			 maker.Reader.Data[cb.DataOffset + 3] == (byte) '0' )
		{
			double Level(int i) => maker.Reader.U16(cb.DataOffset + 72 + ( i * 2 ));
			double r = Level(0), g = ( Level(1) + Level(2) ) / 2, b = Level(3);
			if ( r > 0 && g > 0 && b > 0 )
			{
				return [g / r, 1, g / b];
			}
		}

		return null;
	}

	/// <summary>The MakerNote is a TIFF of its own: offsets count from its header</summary>
	private static MakerNoteData? ReadMakerNote(TiffReader tiff, TiffIfd ifd0)
	{
		var exifOffset = ifd0.UInt(TagExifIfd, 0);
		if ( exifOffset == 0 )
		{
			return null;
		}

		var exif = tiff.ReadIfdAt(exifOffset);
		if ( !exif.Entries.TryGetValue(TagMakerNote, out var note) || note.Count < 18 ||
			 note.DataOffset < 0 || note.DataOffset + note.Count > tiff.Data.Length )
		{
			return null;
		}

		var start = (int) note.DataOffset;
		// "Nikon\0" + 2 byte version + 2 unused, then a TIFF header (type 3 notes)
		if ( tiff.Data[start] != (byte) 'N' || tiff.Data[start + 6] != 2 )
		{
			return null;
		}

		var inner = new byte[note.Count - 10];
		Array.Copy(tiff.Data, start + 10, inner, 0, inner.Length);
		try
		{
			var reader = new TiffReader(inner);
			var ifd = reader.ReadIfdAt(reader.U32(4));
			return new MakerNoteData(reader, ifd);
		}
		catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
		{
			return null;
		}
	}

	private sealed class MakerNoteData(TiffReader reader, TiffIfd ifd)
	{
		public TiffReader Reader { get; } = reader;
		public TiffIfd Ifd { get; } = ifd;
		public Dictionary<ushort, TiffEntry> Entries => Ifd.Entries;
		public uint[]? UInts(ushort tag) => Ifd.UInts(tag);
	}

	private sealed class BitReader(byte[] data, int offset, int length)
	{
		private readonly int _end = Math.Min(data.Length, offset + length);
		private ulong _buffer;
		private int _count;
		private int _pos = offset;
		private int _padding;

		/// <summary>True once more than a few bytes were read past the end of the strip</summary>
		public bool Overrun => _padding > 8;

		public int Peek(int n)
		{
			Fill();
			return (int) ( ( _buffer >> ( _count - n ) ) & ( ( 1UL << n ) - 1 ) );
		}

		public void Skip(int n) => _count -= n;

		public int Bits(int n)
		{
			var v = Peek(n);
			Skip(n);
			return v;
		}

		private void Fill()
		{
			while ( _count <= 48 )
			{
				ulong b = 0;
				if ( _pos < _end )
				{
					b = data[_pos++];
				}
				else
				{
					_padding++;
				}

				_buffer = ( _buffer << 8 ) | b;
				_count += 8;
			}
		}
	}

	/// <summary>Canonical prefix code, decoded through one table lookup</summary>
	private sealed class HuffmanTable
	{
		private readonly int _maxLength;
		private readonly ushort[] _lookup;

		public HuffmanTable(byte[] description)
		{
			var counts = description.Take(16).ToArray();
			_maxLength = 16;
			// the tables are constants with at least one code
			while ( counts[_maxLength - 1] == 0 )
			{
				_maxLength--;
			}

			_lookup = new ushort[1 << _maxLength];
			var next = 0;
			var symbol = 16;
			for ( var len = 1; len <= _maxLength; len++ )
			{
				for ( var i = 0; i < counts[len - 1]; i++, symbol++ )
				{
					var value = symbol < description.Length ? description[symbol] : (byte) 0;
					var span = 1 << ( _maxLength - len );
					for ( var j = 0; j < span && next < _lookup.Length; j++ )
					{
						_lookup[next++] = (ushort) ( ( len << 8 ) | value );
					}
				}
			}
		}

		public int ReadSymbol(BitReader reader)
		{
			var entry = _lookup[reader.Peek(_maxLength)];
			// the tables are complete, so every bit pattern is a code
			reader.Skip(entry >> 8);
			return entry & 0xff;
		}
	}
}
