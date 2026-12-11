using System;
using starsky.foundation.rawdecode.Decoders;
using starsky.foundation.rawdecode.Models;

namespace starsky.foundation.rawdecode;

/// <summary>
///     Decodes sensor data of RAW files without any external library or embedded preview.
///     Supported: Canon CR2 (not sRAW), DNG (CFA: uncompressed, lossless JPEG, deflate) and
///     Sony ARW (ARW2, uncompressed, lossless; not the old ARW1) and
///     Nikon NEF/NRW (uncompressed, packed and Huffman coded; not High Efficiency) and
///     Fujifilm RAF (uncompressed and lossless compressed, Bayer and X-Trans) and
///     Panasonic RW2 (RawFormat 2-4 and 6), Olympus ORF (uncompressed and 12/14 bit compressed) and
///     Pentax PEF (packed 12 bit and Huffman compressed).
/// </summary>
public static class RawDecoder
{
	// Order matters: a Sony DNG must reach the DNG decoder before the generic Sony check
	private static readonly IRawDecoder[] Decoders =
	[
		new RawDecoderAdapter("Canon CR2", Cr2Decoder.IsCr2, Cr2Decoder.Decode),
		new RawDecoderAdapter("Adobe DNG", DngDecoder.IsDng, DngDecoder.Decode),
		new RawDecoderAdapter("Sony ARW", ArwDecoder.IsArw, ArwDecoder.Decode),
		new RawDecoderAdapter("Nikon NEF", NefDecoder.IsNef, NefDecoder.Decode),
		new RawDecoderAdapter("Fujifilm RAF", RafDecoder.IsRaf, RafDecoder.Decode),
		new RawDecoderAdapter("Panasonic RW2", Rw2Decoder.IsRw2, Rw2Decoder.Decode),
		new RawDecoderAdapter("Olympus ORF", OrfDecoder.IsOrf, OrfDecoder.Decode),
		new RawDecoderAdapter("Pentax PEF", PefDecoder.IsPef, PefDecoder.Decode)
	];

	/// <exception cref="NotSupportedException">Format or variant is not supported (yet)</exception>
	/// <exception cref="System.IO.InvalidDataException">File is corrupt or truncated</exception>
	public static RawImage Decode(byte[] data)
	{
		foreach ( var decoder in Decoders )
		{
			if ( decoder.CanDecode(data) )
			{
				return decoder.Decode(data);
			}
		}

		throw new NotSupportedException("Unsupported RAW format");
	}
}
