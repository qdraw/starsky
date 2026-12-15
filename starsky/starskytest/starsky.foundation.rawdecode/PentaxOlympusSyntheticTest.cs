using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Decoders;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Pentax PEF and Olympus ORF files built in memory</summary>
[TestClass]
public sealed class PentaxOlympusSyntheticTest
{
	private const int Size = 16;

	private static ushort[] Pattern(int width = Size, int height = Size)
	{
		var samples = new ushort[width * height];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( 300 + ( ( ( i / width * 7 ) + ( i % width * 13 ) ) % 90 ) );
		}

		return samples;
	}

	private static byte[] Le16(ushort[] samples, int shift = 0)
	{
		var bytes = new byte[samples.Length * 2];
		for ( var i = 0; i < samples.Length; i++ )
		{
			BitConverter.GetBytes(( ushort ) ( samples[i] << shift )).CopyTo(bytes, i * 2);
		}

		return bytes;
	}

	private static ushort[] Crop(ushort[] samples, int width, int left, int top, int w, int h)
	{
		var result = new ushort[w * h];
		for ( var y = 0; y < h; y++ )
		{
			Array.Copy(samples, ( ( top + y ) * width ) + left, result, y * w, w);
		}

		return result;
	}

	private static Entry Shorts(ushort tag, params ushort[] values) => SyntheticNef.Short(tag, values);

	#region Pentax

	private enum Note { None, Aoc, Pentax, Unknown }

	private sealed record PefOptions(
		int Width = Size,
		int Height = Size,
		ushort Bits = 12,
		ushort Compression = 65535,
		Note Note = Note.Aoc,
		string Make = "PENTAX Corporation",
		string Model = "PENTAX K-x",
		bool Exif = true,
		Entry? Cfa = null,
		List<Entry>? NoteEntries = null);

	private static byte[] Pef(byte[] stream, PefOptions o)
	{
		var tiff = new SyntheticTiff();
		var stripOffset = tiff.Append(stream);
		var exif = new List<Entry>();
		if ( o.Cfa != null )
		{
			exif.Add(o.Cfa);
		}

		if ( o.Note != Note.None )
		{
			var start = tiff.Position;
			var entries = o.NoteEntries ?? [Shorts(0x200, 100, 110, 120, 130)];
			switch ( o.Note )
			{
				case Note.Aoc:
					tiff.Append([( byte ) 'A', ( byte ) 'O', ( byte ) 'C', 0, ( byte ) 'I', ( byte ) 'I']);
					tiff.WriteIfd(entries);
					break;
				case Note.Pentax:
					tiff.Append(Encoding.ASCII.GetBytes("PENTAX \0II"));
					tiff.WriteIfd(entries, start);
					break;
				default:
					tiff.Append(new byte[32]);
					break;
			}

			exif.Add(SyntheticTiff.Pointer(37500, 7, ( uint ) ( tiff.Position - start ), start));
		}

		var ifd0 = new List<Entry>
		{
			SyntheticNef.Long(256, (uint) o.Width),
			SyntheticNef.Long(257, (uint) o.Height),
			SyntheticNef.Short(258, o.Bits),
			SyntheticNef.Short(259, o.Compression),
			SyntheticNef.Ascii(271, o.Make),
			SyntheticNef.Ascii(272, o.Model),
			SyntheticNef.Long(273, (uint) stripOffset),
			SyntheticNef.Long(279, (uint) stream.Length)
		};
		if ( o.Exif )
		{
			ifd0.Add(SyntheticTiff.Pointer(34665, 4, 1, tiff.WriteIfd(exif)));
		}

		return tiff.Finish(tiff.WriteIfd(ifd0));
	}

	/// <summary>Twelve symbols (difference lengths 0-11), each a 4 bit prefix</summary>
	private static Entry HuffmanTable(int firstCode = 0)
	{
		const int depth = 12;
		var blob = new byte[2 + 12 + ( 2 * depth ) + depth];
		for ( var c = 0; c < depth; c++ )
		{
			BitConverter.GetBytes(( ushort ) ( ( c * 256 ) + firstCode )).CopyTo(blob, 14 + ( 2 * c ));
			blob[14 + ( 2 * depth ) + c] = 4;
		}

		return SyntheticNef.Undefined(0x220, blob);
	}

	private static byte[] EncodePentax(ushort[] pixels, int width, int height)
	{
		var bits = new List<bool>();

		void Write(int value, int length)
		{
			for ( var i = length - 1; i >= 0; i-- )
			{
				bits.Add(( ( value >> i ) & 1 ) == 1);
			}
		}

		var vertical = new int[4];
		var horizontal = new int[2];
		for ( var row = 0; row < height; row++ )
		{
			for ( var col = 0; col < width; col++ )
			{
				var index = ( ( row & 1 ) * 2 ) + col;
				var prediction = col < 2 ? vertical[index] : horizontal[col & 1];
				var value = pixels[( row * width ) + col];
				var diff = value - prediction;
				var length = 0;
				while ( ( 1 << length ) <= Math.Abs(diff) )
				{
					length++;
				}

				Write(length, 4);
				if ( length > 0 )
				{
					Write(diff > 0 ? diff : diff + ( 1 << length ) - 1, length);
				}

				if ( col < 2 )
				{
					vertical[index] = value;
				}

				horizontal[col & 1] = value;
			}
		}

		var bytes = new byte[( bits.Count + 7 ) / 8];
		for ( var i = 0; i < bits.Count; i++ )
		{
			if ( bits[i] )
			{
				bytes[i / 8] |= ( byte ) ( 0x80 >> ( i % 8 ) );
			}
		}

		return bytes;
	}

	private static List<Entry> PentaxNote(params Entry[] extra)
	{
		var entries = new List<Entry>
		{
			Shorts(0x200, 100, 110, 120, 130), Shorts(0x201, 200, 100, 100, 400), HuffmanTable()
		};
		entries.AddRange(extra);
		return entries;
	}

	[TestMethod]
	public void Pef_Huffman_AocNote_RoundTripsPixelsAndColourTags()
	{
		var pixels = Pattern();
		var file = Pef(EncodePentax(pixels, Size, Size), new PefOptions(NoteEntries: PentaxNote()));
		Assert.IsTrue(PefDecoder.IsPef(file));

		var raw = PefDecoder.Decode(file);
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.AreEqual("PENTAX", raw.Make);
		Assert.AreEqual(4095, raw.WhiteLevel);
		Assert.AreSequenceEqual(new double[] { 100, 115, 115, 130 }, raw.BlackLevel);
		Assert.AreSequenceEqual(new[] { 0.5, 1, 0.25 }, raw.AsShotNeutral);
		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 }, raw.CfaPattern);
	}

	[TestMethod]
	public void Pef_PentaxNoteWithCropTags_CropsAndUsesExifCfa()
	{
		var pixels = Pattern(24, 24);
		var note = PentaxNote(Shorts(0x38, 2, 2), Shorts(0x39, 16, 16));
		var file = Pef(EncodePentax(pixels, 24, 24),
			new PefOptions(24, 24, Note: Note.Pentax, NoteEntries: note,
				Cfa: SyntheticTiff.CfaPattern(2, 1, 1, 0)));

		var raw = PefDecoder.Decode(file);
		Assert.AreEqual(16, raw.Width);
		Assert.AreEqual(16, raw.Height);
		Assert.AreSequenceEqual(Crop(pixels, 24, 2, 2, 16, 16), raw.Mosaic);
		Assert.AreSequenceEqual(new byte[] { 2, 1, 1, 0 }, raw.CfaPattern);
		Assert.AreSequenceEqual(new double[] { 130, 115, 115, 100 }, raw.BlackLevel);
	}

	[TestMethod]
	public void Pef_Packed12_ReadsMostSignificantBitsFirst()
	{
		var pixels = Pattern();
		var file = Pef(SyntheticNef.Pack12(pixels),
			new PefOptions(Compression: 32773, Note: Note.Pentax));

		var raw = PefDecoder.Decode(file);
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Pef_K3_WithoutCropTags_DropsShieldedBorder()
	{
		var width = 6080;
		var stream = new byte[width * Size * 3 / 2];
		var file = Pef(stream,
			new PefOptions(width, Size, Compression: 32773, Model: "PENTAX K-3",
				Make: "RICOH IMAGING COMPANY, LTD."));
		Assert.IsTrue(PefDecoder.IsPef(file));

		var raw = PefDecoder.Decode(file);
		Assert.AreEqual(6040, raw.Width);
		Assert.AreEqual("PENTAX", raw.Make);
	}

	[TestMethod]
	public void Pef_WithDngVersionTag_IsNotPef()
	{
		var tiff = new SyntheticTiff();
		var ifd0 = new List<Entry>
		{
			SyntheticNef.Ascii(271, "PENTAX"), SyntheticNef.Short(259, 65535),
			SyntheticNef.Undefined(50706, [1, 4, 0, 0])
		};
		Assert.IsFalse(PefDecoder.IsPef(tiff.Finish(tiff.WriteIfd(ifd0))));
	}

	[TestMethod]
	[DataRow(8, 16, 12, "dimensions")]
	[DataRow(16, 16, 10, "bit depth")]
	public void Pef_ImplausibleDescription_Throws(int width, int height, int bits, string reason)
	{
		var file = Pef(new byte[512], new PefOptions(width, height, ( ushort ) bits));
		Assert.ThrowsExactly<InvalidDataException>(() => PefDecoder.Decode(file), reason);
	}

	[TestMethod]
	public void Pef_MissingParts_Throw()
	{
		var stream = EncodePentax(Pattern(), Size, Size);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			PefDecoder.Decode(Pef(stream, new PefOptions(Exif: false))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			PefDecoder.Decode(Pef(stream, new PefOptions(Note: Note.None, Cfa: SyntheticTiff.CfaPattern(0, 1, 1, 2)))));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			PefDecoder.Decode(Pef(stream, new PefOptions(Note: Note.Unknown))));
		// no Huffman table in the note
		Assert.ThrowsExactly<InvalidDataException>(() =>
			PefDecoder.Decode(Pef(stream, new PefOptions())));
		// a code that does not fit in 12 bits
		Assert.ThrowsExactly<InvalidDataException>(() =>
			PefDecoder.Decode(Pef(stream, new PefOptions(NoteEntries: [HuffmanTable(4000)]))));
	}

	[TestMethod]
	public void Pef_UnsupportedLayout_Throws()
	{
		// packed bytes are only handled for 12 bit data
		var file = Pef(new byte[Size * Size * 2], new PefOptions(Bits: 14, Compression: 32773));
		Assert.ThrowsExactly<NotSupportedException>(() => PefDecoder.Decode(file));
	}

	#endregion

	#region Olympus

	private enum OrfNote { None, Version1, Version2, Unknown }

	private sealed record OrfOptions(
		int Width = Size,
		int Height = Size,
		OrfNote Note = OrfNote.Version1,
		bool Exif = true,
		Entry? Cfa = null,
		List<Entry>? Main = null,
		List<Entry>? Processing = null,
		bool StripOutsideFile = false,
		StripMode Strips = StripMode.Normal,
		bool Big = false);

	public enum StripMode { Normal, None, Mismatched, Overlapping }

	private static List<Entry> OlympusProcessing(int bits = 12, bool crop = true)
	{
		var sub = new List<Entry>
		{
			Shorts(0x100, 512, 256), Shorts(0x600, 10, 20, 30, 40), Shorts(0x611, (ushort) bits)
		};
		if ( crop )
		{
			sub.AddRange([Shorts(0x612, 2), Shorts(0x613, 2), Shorts(0x614, 16), Shorts(0x615, 16)]);
		}

		return sub;
	}

	private static byte[] Orf(byte[] stream, OrfOptions o)
	{
		var tiff = new SyntheticTiff(0x4f52, o.Big);
		var stripOffset = tiff.Append(stream);
		var exif = new List<Entry>();
		if ( o.Cfa != null )
		{
			exif.Add(o.Cfa);
		}

		if ( o.Note != OrfNote.None )
		{
			var main = new List<Entry>(o.Main ?? []);
			var start = 0;
			var length = 0;
			switch ( o.Note )
			{
				case OrfNote.Version1:
					// entries are relative to the file, so the processing IFD can come first
					if ( o.Processing != null )
					{
						main.Add(SyntheticTiff.Pointer(0x2040, 13, 1, tiff.WriteIfd(o.Processing)));
					}

					start = tiff.Position;
					tiff.Append(Encoding.ASCII.GetBytes("OLYMP\0\u0001\0"));
					tiff.WriteIfd(main);
					length = tiff.Position - start;
					break;
				case OrfNote.Version2:
					start = tiff.Position;
					tiff.Append(Encoding.ASCII.GetBytes("OLYMPUS\0II\u0003\0"));
					if ( o.Processing != null )
					{
						main.Add(SyntheticTiff.Pointer(0x2040, 13, 1, 0));
						var subOffset = start + 12 + SyntheticTiff.IfdLength(main);
						main[^1] = SyntheticTiff.Pointer(0x2040, 13, 1, subOffset - start);
						tiff.WriteIfd(main, start);
						tiff.WriteIfd(o.Processing, start);
					}
					else
					{
						tiff.WriteIfd(main, start);
					}

					length = tiff.Position - start;
					break;
				default:
					start = tiff.Position;
					tiff.Append(new byte[32]);
					length = 32;
					break;
			}

			// a LONG typed pointer is swapped with the rest of a big endian file
			exif.Add(SyntheticTiff.Pointer(37500, ( ushort ) ( o.Big ? 4 : 7 ), ( uint ) length, start));
		}

		var ifd0 = new List<Entry>
		{
			SyntheticNef.Long(256, (uint) o.Width),
			SyntheticNef.Long(257, (uint) o.Height),
			SyntheticNef.Short(259, 1),
			SyntheticNef.Ascii(271, "OLYMPUS IMAGING CORP."),
			SyntheticNef.Ascii(272, "E-1"),
			SyntheticNef.Long(273, o.StripOutsideFile ? 100000u : (uint) stripOffset),
			SyntheticNef.Short(274, 6),
			SyntheticNef.Long(279, (uint) stream.Length)
		};
		switch ( o.Strips )
		{
			case StripMode.None:
				ifd0.RemoveAll(e => e.Tag is 273 or 279);
				break;
			case StripMode.Mismatched:
				ifd0.RemoveAll(e => e.Tag == 273);
				ifd0.Add(new Entry(273, 4, 2, new byte[8]));
				break;
			case StripMode.Overlapping:
				ifd0.RemoveAll(e => e.Tag is 273 or 279);
				ifd0.Add(new Entry(273, 4, 2,
					[.. BitConverter.GetBytes(( uint ) stripOffset), .. BitConverter.GetBytes(( uint ) stripOffset)]));
				ifd0.Add(new Entry(279, 4, 2,
					[.. BitConverter.GetBytes(( uint ) stream.Length), .. BitConverter.GetBytes(( uint ) stream.Length)]));
				break;
		}

		if ( o.Exif )
		{
			ifd0.Add(SyntheticTiff.Pointer(34665, 4, 1, tiff.WriteIfd(exif)));
		}

		return tiff.Finish(tiff.WriteIfd(ifd0));
	}

	[TestMethod]
	public void Orf_IsOrf_RecognisesBothByteOrders()
	{
		var file = new byte[32];
		file[0] = file[1] = ( byte ) 'M';
		file[2] = ( byte ) 'O';
		file[3] = ( byte ) 'R';
		Assert.IsTrue(OrfDecoder.IsOrf(file));
		Assert.ThrowsExactly<InvalidDataException>(() => OrfDecoder.Decode(new byte[32]));
	}

	[TestMethod]
	public void Orf_Uncompressed_Version1Note_CropsToProcessingArea()
	{
		var pixels = Pattern(24, 24);
		var file = Orf(Le16(pixels, 4),
			new OrfOptions(24, 24, Processing: OlympusProcessing(), Cfa: SyntheticTiff.CfaPattern(0, 1, 1, 2)));

		var raw = OrfDecoder.Decode(file);
		Assert.AreEqual(16, raw.Width);
		Assert.AreEqual(16, raw.Height);
		Assert.AreSequenceEqual(Crop(pixels, 24, 2, 2, 16, 16), raw.Mosaic);
		Assert.AreEqual(4095, raw.WhiteLevel);
		Assert.AreSequenceEqual(new double[] { 10, 25, 25, 40 }, raw.BlackLevel);
		Assert.AreSequenceEqual(new[] { 0.5, 1, 1 }, raw.AsShotNeutral);
		Assert.AreEqual(6, raw.Orientation);
		Assert.AreEqual("E-1", raw.Model);
	}

	[TestMethod]
	public void Orf_Version2Note_WithoutProcessing_UsesMainTags()
	{
		var pixels = Pattern();
		var main = new List<Entry>
		{
			Shorts(0x102c, 12), Shorts(0x1012, 8, 16, 24, 32), Shorts(0x1017, 512),
			Shorts(0x1018, 128)
		};
		var file = Orf(Le16(pixels, 4), new OrfOptions(Note: OrfNote.Version2, Main: main));

		var raw = OrfDecoder.Decode(file);
		Assert.AreEqual(Size, raw.Width);
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.AreSequenceEqual(new double[] { 8, 20, 20, 32 }, raw.BlackLevel);
		Assert.AreSequenceEqual(new[] { 0.5, 1, 2 }, raw.AsShotNeutral);
	}

	[TestMethod]
	public void Orf_Version2Note_WithProcessing_ScalesFourteenBitBlackLevel()
	{
		var pixels = Pattern();
		var file = Orf(Le16(pixels, 2),
			new OrfOptions(Note: OrfNote.Version2, Processing: OlympusProcessing(14, false)));

		var raw = OrfDecoder.Decode(file);
		Assert.AreEqual(16383, raw.WhiteLevel);
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.AreSequenceEqual(new double[] { 40, 100, 100, 160 }, raw.BlackLevel);
	}

	[TestMethod]
	public void Orf_InvalidCrop_KeepsWholeImage()
	{
		var sub = OlympusProcessing();
		sub.RemoveAll(e => e.Tag == 0x614);
		sub.Add(Shorts(0x614, 40));
		var raw = OrfDecoder.Decode(Orf(Le16(Pattern(), 4), new OrfOptions(Processing: sub)));
		Assert.AreEqual(Size, raw.Width);
	}

	[TestMethod]
	public void Orf_ExifCfaWithUnknownColour_Throws()
	{
		var file = Orf(Le16(Pattern(), 4),
			new OrfOptions(Processing: OlympusProcessing(), Cfa: SyntheticTiff.CfaPattern(0, 1, 1, 3)));
		Assert.ThrowsExactly<InvalidDataException>(() => OrfDecoder.Decode(file));
	}

	[TestMethod]
	public void Orf_ExifCfaWithOtherDimensions_FallsBackToRggb()
	{
		var cfa = SyntheticNef.Undefined(41730, [4, 0, 2, 0, 2, 1, 1, 0]);
		var raw = OrfDecoder.Decode(Orf(Le16(Pattern(), 4), new OrfOptions(Cfa: cfa,
			Main: [Shorts(0x102c, 12)])));
		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 }, raw.CfaPattern);
	}

	[TestMethod]
	public void Orf_BrokenFiles_Throw()
	{
		var stream = Le16(Pattern(), 4);
		var main = new List<Entry> { Shorts(0x102c, 12) };
		Assert.ThrowsExactly<InvalidDataException>(() =>
			OrfDecoder.Decode(Orf(stream, new OrfOptions(Exif: false))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			OrfDecoder.Decode(Orf(stream, new OrfOptions(Note: OrfNote.None, Cfa: SyntheticTiff.CfaPattern(0, 1, 1, 2)))));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			OrfDecoder.Decode(Orf(stream, new OrfOptions(Note: OrfNote.Unknown))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			OrfDecoder.Decode(Orf(stream, new OrfOptions(Main: main, StripOutsideFile: true))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			OrfDecoder.Decode(Orf(stream, new OrfOptions(8, 8, Main: main))));
		// eight bit data and a stream of the wrong size
		Assert.ThrowsExactly<NotSupportedException>(() =>
			OrfDecoder.Decode(Orf(stream, new OrfOptions(Main: [Shorts(0x102c, 8)]))));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			OrfDecoder.Decode(Orf(new byte[100], new OrfOptions(Main: main))));
	}

	private static byte[] OlympusStream(int length)
	{
		// marker byte 1 and two zero bytes, then bits that are only meant to exercise the decoder
		var stream = new byte[length];
		stream[0] = 1;
		uint state = 12345;
		for ( var i = 3; i < length; i++ )
		{
			state = ( state * 1103515245 ) + 12345;
			stream[i] = ( byte ) ( state >> 16 );
		}

		return stream;
	}

	private static global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Parameters
		OlympusParameters(int t643, int t644 = 3) => new()
		{
			T640 = 2,
			T641 = 4,
			T642 = 128,
			T643 = t643,
			T644 = t644,
			T645 = 4,
			T646 = 2,
			T647 = 2,
			T648 = 3,
			T649 = 3,
			T650 = 4,
			T651 = 12,
			T652 = 12,
			T653 = 1
		};

	[TestMethod]
	[DataRow(0, 3)]
	[DataRow(1, 3)]
	[DataRow(2, 3)]
	[DataRow(2, 15)]
	public void OlympusCompressed_AnyStream_FillsTheWholeMosaic(int t643, int t644)
	{
		var mosaic = global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Decode(
			OlympusStream(4000), 0, 4000, 32, 16, OlympusParameters(t643, t644));
		Assert.HasCount(32 * 16, mosaic);
	}

	[TestMethod]
	public void OlympusCompressed_ParametersOutOfRange_Throw()
	{
		var bad = new global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Parameters
		{
			T640 = 40,
			T653 = 1
		};
		Assert.ThrowsExactly<NotSupportedException>(() =>
			global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Decode(
				OlympusStream(100), 0, 100, 16, 16, bad));
	}

	[TestMethod]
	public void Orf_Compressed_UsesCodeParametersFromTheNote()
	{
		var sub = OlympusProcessing(12, false);
		var p = OlympusParameters(1);
		ushort[] values = [(ushort) p.T640, (ushort) p.T641, (ushort) p.T642, (ushort) p.T643,
			(ushort) p.T644, (ushort) p.T645, (ushort) p.T646, (ushort) p.T647, (ushort) p.T648,
			(ushort) p.T649];
		for ( var i = 0; i < values.Length; i++ )
		{
			sub.Add(Shorts(( ushort ) ( 0x640 + i ), values[i]));
		}

		sub.AddRange([Shorts(0x650, (ushort) p.T650), Shorts(0x651, (ushort) p.T651),
			Shorts(0x652, (ushort) p.T652), Shorts(0x653, (ushort) p.T653)]);
		var raw = OrfDecoder.Decode(Orf(OlympusStream(900),
			new OrfOptions(Note: OrfNote.Version2, Processing: sub)));
		Assert.HasCount(Size * Size, raw.Mosaic);
	}


	[TestMethod]
	public void Pef_RawDataOffsetZero_Throws()
	{
		var file = Pef(EncodePentax(Pattern(), Size, Size), new PefOptions(NoteEntries: PentaxNote()));
		SyntheticTiff.PatchValue(file, 273, 0);
		Assert.ThrowsExactly<InvalidDataException>(() => PefDecoder.Decode(file));
	}

	[TestMethod]
	public void Pef_MissingStripLength_UsesTheRestOfTheFile()
	{
		var pixels = Pattern();
		var file = Pef(EncodePentax(pixels, Size, Size), new PefOptions(NoteEntries: PentaxNote()));
		SyntheticTiff.PatchValue(file, 279, 0);
		Assert.AreSequenceEqual(pixels, PefDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	public void Pef_ShortBlackAndZeroWhiteBalance_GiveDefaults()
	{
		var note = new List<Entry>
		{
			Shorts(0x200, 1, 2), Shorts(0x201, 0, 100, 100, 0), HuffmanTable()
		};
		var raw = PefDecoder.Decode(Pef(EncodePentax(Pattern(), Size, Size),
			new PefOptions(NoteEntries: note)));
		Assert.AreSequenceEqual(new double[] { 0, 0, 0, 0 }, raw.BlackLevel);
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Pef_WithoutMake_IsNotDetected()
	{
		var tiff = new SyntheticTiff();
		Assert.IsFalse(PefDecoder.IsPef(tiff.Finish(tiff.WriteIfd([SyntheticNef.Short(259, 65535)]))));
	}

	[TestMethod]
	public void Orf_BigEndianFile_ReadsWordsAndTags()
	{
		var pixels = Pattern();
		var words = Le16(pixels, 4);
		for ( var i = 0; i < words.Length; i += 2 )
		{
			(words[i], words[i + 1]) = (words[i + 1], words[i]);
		}

		var raw = OrfDecoder.Decode(Orf(words, new OrfOptions(Big: true,
			Main: [Shorts(0x102c, 12), Shorts(0x1017, 512), Shorts(0x1018, 256)])));
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.AreSequenceEqual(new[] { 0.5, 1, 1 }, raw.AsShotNeutral!);
	}

	[TestMethod]
	[DataRow(StripMode.None)]
	[DataRow(StripMode.Mismatched)]
	[DataRow(StripMode.Overlapping)]
	public void Orf_BrokenStripTables_Throw(StripMode mode)
	{
		var file = Orf(Le16(Pattern(), 4), new OrfOptions(Main: [Shorts(0x102c, 12)], Strips: mode));
		Assert.ThrowsExactly<InvalidDataException>(() => OrfDecoder.Decode(file));
	}

	[TestMethod]
	public void Orf_Detection_RejectsShortFilesAndOtherMagic()
	{
		Assert.IsFalse(OrfDecoder.IsOrf(new byte[16]));
		var other = new byte[32];
		other[0] = other[1] = ( byte ) 'I';
		other[2] = ( byte ) 'R';
		other[3] = ( byte ) 'X';
		Assert.IsFalse(OrfDecoder.IsOrf(other));
		other[0] = other[1] = ( byte ) 'M';
		other[2] = ( byte ) 'O';
		other[3] = ( byte ) 'X';
		Assert.IsFalse(OrfDecoder.IsOrf(other));
	}

	private static global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Parameters
		OlympusWith(Action<int[]> change)
	{
		// order: T640..T649 (0-9), T650..T653 (10-13)
		var v = new[] { 2, 4, 128, 1, 3, 4, 2, 2, 3, 3, 4, 12, 12, 1 };
		change(v);
		return new global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Parameters
		{
			T640 = v[0],
			T641 = v[1],
			T642 = v[2],
			T643 = v[3],
			T644 = v[4],
			T645 = v[5],
			T646 = v[6],
			T647 = v[7],
			T648 = v[8],
			T649 = v[9],
			T650 = v[10],
			T651 = v[11],
			T652 = v[12],
			T653 = v[13]
		};
	}

	[TestMethod]
	[DataRow(0, 13)]
	[DataRow(1, 31)]
	[DataRow(3, 3)]
	[DataRow(4, 16)]
	[DataRow(5, 31)]
	[DataRow(6, -1)]
	[DataRow(11, 16)]
	[DataRow(12, -1)]
	[DataRow(13, 0)]
	[DataRow(13, 9)]
	public void OlympusCompressed_ParameterOutOfRange_Throws(int index, int value)
	{
		var p = OlympusWith(v => v[index] = value);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Decode(
				OlympusStream(100), 0, 100, 16, 16, p));
	}

	[TestMethod]
	public void OlympusCompressed_NegativeBitCount_Throws()
	{
		var p = OlympusWith(v => v[9] = -3);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Decode(
				OlympusStream(2000), 0, 2000, 16, 16, p));
	}

	[TestMethod]
	[DataRow(3, 0)]
	[DataRow(15, 0)]
	[DataRow(3, 2)]
	public void OlympusCompressed_LongRunsOfZeros_TakeTheEscapeRoute(int wbits, int t640)
	{
		var p = OlympusWith(v =>
		{
			v[0] = t640;
			v[9] = wbits;
			v[11] = wbits;
			v[12] = 1;
		});
		var stream = new byte[600];
		stream[0] = 1;
		var mosaic = global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Decode(
			stream, 0, stream.Length, 32, 8, p);
		Assert.HasCount(32 * 8, mosaic);
	}

	[TestMethod]
	public void OlympusCompressed_StreamThatEndsEarly_IsPaddedWithZeros()
	{
		var mosaic = global::starsky.foundation.rawdecode.Codecs.OlympusCompressedDecoder.Decode(
			OlympusStream(30), 0, 30, 32, 16, OlympusParameters(2));
		Assert.HasCount(32 * 16, mosaic);
	}

	#endregion

	[TestMethod]
	public void Pef_IsPef_AcceptsRicohAndBothCompressions()
	{
		var stream = new byte[Size * Size * 3 / 2];
		Assert.IsTrue(PefDecoder.IsPef(Pef(stream,
			new PefOptions(Make: "RICOH IMAGING COMPANY, LTD.", Compression: 32773))));
		Assert.IsFalse(PefDecoder.IsPef(Pef(stream, new PefOptions(Compression: 1))));
		Assert.IsFalse(PefDecoder.IsPef(Pef(stream, new PefOptions(Make: "Other"))));
	}

	[TestMethod]
	public void Pef_PackedBytesThatAreTooFew_AreNotSupported()
	{
		var file = Pef(new byte[Size * Size], new PefOptions(Compression: 32773));
		Assert.ThrowsExactly<NotSupportedException>(() => PefDecoder.Decode(file));
	}

	[TestMethod]
	public void Pef_WithoutAModel_HasAnEmptyOne()
	{
		var file = Pef(EncodePentax(Pattern(), Size, Size), new PefOptions(NoteEntries: PentaxNote()));
		SyntheticTiff.RenameTag(file, 272);
		Assert.AreEqual(string.Empty, PefDecoder.Decode(file).Model);
	}

	[TestMethod]
	public void Pef_FlatImage_NeedsNoExtraBits()
	{
		// every difference is zero, which is the code of length zero
		var pixels = new ushort[Size * Size];
		var raw = PefDecoder.Decode(Pef(EncodePentax(pixels, Size, Size),
			new PefOptions(NoteEntries: PentaxNote())));
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
	}

	[TestMethod]
	public void Pef_NoteWithoutBlackLevel_GivesZero()
	{
		var raw = PefDecoder.Decode(Pef(EncodePentax(Pattern(), Size, Size),
			new PefOptions(NoteEntries: [HuffmanTable()])));
		Assert.AreSequenceEqual(new double[] { 0, 0, 0, 0 }, raw.BlackLevel);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(13)]
	public void Pef_HuffmanCodeLengthOutOfRange_Throws(int length)
	{
		const int depth = 12;
		var blob = new byte[2 + 12 + ( 2 * depth ) + depth];
		blob[14 + ( 2 * depth )] = ( byte ) length;
		var table = SyntheticNef.Undefined(0x220, blob);
		Assert.ThrowsExactly<InvalidDataException>(() => PefDecoder.Decode(Pef(
			EncodePentax(Pattern(), Size, Size), new PefOptions(NoteEntries: [table]))));
	}

	[TestMethod]
	public void Orf_WithoutNames_UsesTheDefaults()
	{
		var file = Orf(Le16(Pattern(24, 24), 4),
			new OrfOptions(24, 24, Processing: OlympusProcessing(),
				Cfa: SyntheticTiff.CfaPattern(0, 1, 1, 2)));
		SyntheticTiff.RenameTag(file, 271);
		SyntheticTiff.RenameTag(file, 272);
		var raw = OrfDecoder.Decode(file);
		Assert.AreEqual("OLYMPUS", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
	}

	[TestMethod]
	[DataRow("IIRO", true)]
	[DataRow("IIRS", true)]
	[DataRow("MMOR", true)]
	[DataRow("MMSR", true)]
	[DataRow("IXRO", false)]
	[DataRow("MMXR", false)]
	[DataRow("XXRO", false)]
	public void Orf_IsOrf_NeedsOneOfTheFourMagics(string magic, bool expected)
	{
		var file = new byte[32];
		System.Text.Encoding.ASCII.GetBytes(magic).CopyTo(file, 0);
		Assert.AreEqual(expected, OrfDecoder.IsOrf(file));
	}

	[TestMethod]
	public void Orf_NoteDirectoryStoredInPlace_IsRead()
	{
		var pixels = Pattern(24, 24);
		var file = Orf(Le16(pixels, 4),
			new OrfOptions(24, 24, Processing: OlympusProcessing(), Cfa: SyntheticTiff.CfaPattern(0, 1, 1, 2)));
		// the processing pointer becomes a long blob, whose value is the offset of the directory
		for ( var i = 8; i < file.Length - 12; i++ )
		{
			if ( file[i] == 0x40 && file[i + 1] == 0x20 && file[i + 2] == 13 && file[i + 3] == 0 )
			{
				file[i + 2] = 7;
				file[i + 4] = 64;
				break;
			}
		}

		Assert.AreEqual(16, OrfDecoder.Decode(file).Width);
	}

	[TestMethod]
	public void Pef_CompressionThatIsNeitherPentaxNorPacked_IsNotSupported()
	{
		var file = Pef(new byte[Size * Size * 2], new PefOptions(Compression: 1));
		Assert.ThrowsExactly<NotSupportedException>(() => PefDecoder.Decode(file));
	}
}
