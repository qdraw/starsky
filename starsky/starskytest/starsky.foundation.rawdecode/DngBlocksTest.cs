using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>DNG strips, tiles, deflate and predictors, which the single strip fixtures do not reach</summary>
[TestClass]
public sealed class DngBlocksTest
{
	private const int Size = 16;

	internal static ushort[] Pattern(int width = Size, int height = Size)
	{
		var samples = new ushort[width * height];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( 1000 + ( ( ( i / width * 37 ) + ( i % width * 101 ) ) % 5000 ) );
		}

		return samples;
	}

	internal static byte[] Le16(ushort[] samples)
	{
		var bytes = new byte[samples.Length * 2];
		for ( var i = 0; i < samples.Length; i++ )
		{
			BitConverter.GetBytes(samples[i]).CopyTo(bytes, i * 2);
		}

		return bytes;
	}

	internal static byte[] Compress(byte[] data)
	{
		using var ms = new MemoryStream();
		using ( var zlib = new ZLibStream(ms, CompressionLevel.Optimal, true) )
		{
			zlib.Write(data);
		}

		return ms.ToArray();
	}

	/// <summary>Horizontal differencing over <paramref name="stride" /> samples per row</summary>
	internal static ushort[] Differences(ushort[] samples, int width, int stride)
	{
		var result = ( ushort[] ) samples.Clone();
		for ( var i = 0; i < samples.Length; i++ )
		{
			if ( i % width >= stride )
			{
				result[i] = ( ushort ) ( samples[i] - samples[i - stride] );
			}
		}

		return result;
	}

	internal static List<Entry> Common(int width, int height, int bits, ushort compression) =>
	[
		SyntheticNef.Long(256, (uint) width),
		SyntheticNef.Long(257, (uint) height),
		SyntheticNef.Short(258, (ushort) bits),
		SyntheticNef.Short(259, compression),
		SyntheticNef.Short(262, 32803),
		SyntheticNef.Short(277, 1),
		SyntheticNef.Short(33421, 2, 2),
		new(33422, 1, 4, [0, 1, 1, 2]),
		SyntheticNef.Undefined(50706, [1, 4, 0, 0]),
		SyntheticNef.Long(50717, (uint) ( ( 1 << bits ) - 1 ))
	];

	/// <summary>One block per entry; each is placed in the file in order</summary>
	private static byte[] Dng(List<Entry> entries, bool tiled, params byte[][] blocks) =>
		Build(entries, tiled, false, blocks);

	internal static byte[] Build(List<Entry> entries, bool tiled, bool bigEndian,
		params byte[][] blocks)
	{
		var tiff = new SyntheticTiff(42, bigEndian);
		var offsets = new List<byte>();
		var counts = new List<byte>();
		foreach ( var block in blocks )
		{
			offsets.AddRange(BitConverter.GetBytes(( uint ) tiff.Append(block)));
			counts.AddRange(BitConverter.GetBytes(( uint ) block.Length));
		}

		entries.Add(new Entry(( ushort ) ( tiled ? 324 : 273 ), 4, ( uint ) blocks.Length,
			offsets.ToArray()));
		entries.Add(new Entry(( ushort ) ( tiled ? 325 : 279 ), 4, ( uint ) blocks.Length,
			counts.ToArray()));
		return tiff.Finish(tiff.WriteIfd(entries));
	}

	[TestMethod]
	public void Deflate_WithHorizontalPredictor_RestoresTheSamples()
	{
		var pixels = Pattern();
		var entries = Common(Size, Size, 16, 8);
		entries.Add(SyntheticNef.Short(317, 2));
		var file = Dng(entries, false, Compress(Le16(Differences(pixels, Size, 1))));
		Assert.AreSequenceEqual(pixels, RawDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	[DataRow(34892, 2)]
	[DataRow(34893, 4)]
	public void Deflate_WithStridedPredictor_RestoresTheSamples(int predictor, int stride)
	{
		var pixels = Pattern();
		var entries = Common(Size, Size, 16, 32946);
		entries.Add(SyntheticNef.Short(317, ( ushort ) predictor));
		var file = Dng(entries, false, Compress(Le16(Differences(pixels, Size, stride))));
		Assert.AreSequenceEqual(pixels, RawDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	public void Deflate_StreamLargerThanTheBlock_Throws()
	{
		var entries = Common(Size, Size, 16, 8);
		var file = Dng(entries, false, Compress(new byte[1 << 20]));
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(file));
	}

	[TestMethod]
	public void Strips_AreAssembledAndTheLastOneMayBeShort()
	{
		var pixels = Pattern(Size, 10);
		var entries = Common(Size, 10, 16, 1);
		entries.Add(SyntheticNef.Long(278, 6));
		var file = Dng(entries, false, Le16(pixels[..( 6 * Size )]), Le16(pixels[( 6 * Size )..]));
		Assert.AreSequenceEqual(pixels, RawDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	public void Tiles_AreCopiedToTheirPosition()
	{
		var pixels = Pattern();
		var tiles = new List<byte[]>();
		for ( var ty = 0; ty < 2; ty++ )
		{
			for ( var tx = 0; tx < 2; tx++ )
			{
				var tile = new ushort[8 * 8];
				for ( var y = 0; y < 8; y++ )
				{
					Array.Copy(pixels, ( ( ( ty * 8 ) + y ) * Size ) + ( tx * 8 ), tile, y * 8, 8);
				}

				tiles.Add(Le16(tile));
			}
		}

		var entries = Common(Size, Size, 16, 1);
		entries.Add(SyntheticNef.Long(322, 8));
		entries.Add(SyntheticNef.Long(323, 8));
		Assert.AreSequenceEqual(pixels, RawDecoder.Decode(Dng(entries, true, tiles.ToArray())).Mosaic);
	}

	[TestMethod]
	public void Uncompressed_EightAndTenBitSamples_AreUnpacked()
	{
		var eight = new byte[Size * Size];
		for ( var i = 0; i < eight.Length; i++ )
		{
			eight[i] = ( byte ) i;
		}

		var raw = RawDecoder.Decode(Dng(Common(Size, Size, 8, 1), false, eight));
		Assert.AreEqual(255, raw.Mosaic[255]);

		// ten bit samples, most significant bit first, rows padded to bytes: 16 x 10 bits = 20 bytes
		var ten = new byte[20 * Size];
		for ( var y = 0; y < Size; y++ )
		{
			ten[y * 20] = 0xFF;
			ten[( y * 20 ) + 1] = 0xC0;
		}

		var tenRaw = RawDecoder.Decode(Dng(Common(Size, Size, 10, 1), false, ten));
		Assert.AreEqual(1023, tenRaw.Mosaic[0]);
		Assert.AreEqual(0, tenRaw.Mosaic[1]);
	}

	[TestMethod]
	public void LinearizationTable_MapsTheSamples()
	{
		var entries = Common(Size, Size, 16, 1);
		var table = new byte[4096 * 2];
		for ( var i = 0; i < 4096; i++ )
		{
			BitConverter.GetBytes(( ushort ) ( i / 2 )).CopyTo(table, i * 2);
		}

		entries.Add(new Entry(50712, 3, 4096, table));
		var pixels = new ushort[Size * Size];
		Array.Fill(pixels, ( ushort ) 200);
		Array.Fill(pixels, ( ushort ) 60000, 0, 4);
		var raw = RawDecoder.Decode(Dng(entries, false, Le16(pixels)));
		Assert.AreEqual(100, raw.Mosaic[10]);
		// values past the end of the table use its last entry
		Assert.AreEqual(2047, raw.Mosaic[0]);
	}

	[TestMethod]
	public void BrokenBlocks_Throw()
	{
		var block = Le16(Pattern());

		var threeSamples = Common(Size, Size, 16, 1);
		threeSamples.RemoveAll(e => e.Tag == 277);
		threeSamples.Add(SyntheticNef.Short(277, 3));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Dng(threeSamples, false, block)));

		var signed = Common(Size, Size, 16, 1);
		signed.Add(SyntheticNef.Short(339, 2));
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(Dng(signed, false, block)));

		var badPredictor = Common(Size, Size, 16, 1);
		badPredictor.Add(SyntheticNef.Short(317, 9));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Dng(badPredictor, false, block)));

		var predictorOnTwelveBit = Common(Size, Size, 12, 1);
		predictorOnTwelveBit.Add(SyntheticNef.Short(317, 2));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Dng(predictorOnTwelveBit, false, block)));

		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Dng(Common(Size, Size, 16, 99), false, block)));

		// two strips of 16 rows each for a 16 row image
		var wrongCount = Common(Size, Size, 16, 1);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Dng(wrongCount, false, block, block)));

		var tileZero = Common(Size, Size, 16, 1);
		tileZero.Add(SyntheticNef.Long(322, 0));
		tileZero.Add(SyntheticNef.Long(323, 8));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Dng(tileZero, true, block)));

		var tooShort = Common(Size, Size, 16, 1);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Dng(tooShort, false, new byte[100])));
	}
}
