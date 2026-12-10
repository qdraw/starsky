using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SkiaSharp;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

[TestClass]
public sealed class PngDownscalerTests
{
	/// <summary>
	///     Hand written PNG so every colour type, bit depth and filter can be tested
	/// </summary>
	private static byte[] CreatePng(int width, int height, int bitDepth, int colorType,
		byte[] pixelBytes, int filter = 0, int interlace = 0, int idatChunks = 1,
		byte[]? palette = null, byte[]? paletteAlpha = null, bool addIend = true)
	{
		var channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };
		var bpp = Math.Max(1, channels * bitDepth / 8);
		var rowLength = width * channels * bitDepth / 8;

		var raw = new MemoryStream();
		var previous = new byte[rowLength];
		for ( var y = 0; y < height; y++ )
		{
			var row = new byte[rowLength];
			Array.Copy(pixelBytes, y * rowLength, row, 0, rowLength);
			raw.WriteByte(( byte ) filter);
			for ( var i = 0; i < rowLength; i++ )
			{
				var left = i >= bpp ? row[i - bpp] : 0;
				var up = previous[i];
				var upLeft = i >= bpp ? previous[i - bpp] : 0;
				var prediction = filter switch
				{
					0 => 0,
					1 => left,
					2 => up,
					3 => ( left + up ) / 2,
					4 => Paeth(left, up, upLeft),
					_ => 0
				};
				raw.WriteByte(( byte ) ( row[i] - prediction ));
			}

			previous = row;
		}

		var compressed = new MemoryStream();
		using ( var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, true) )
		{
			zlib.Write(raw.ToArray());
		}

		var png = new MemoryStream();
		png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
		var ihdr = new byte[13];
		WriteInt(ihdr, 0, width);
		WriteInt(ihdr, 4, height);
		ihdr[8] = ( byte ) bitDepth;
		ihdr[9] = ( byte ) colorType;
		ihdr[12] = ( byte ) interlace;
		WriteChunk(png, "IHDR", ihdr);
		if ( palette != null )
		{
			WriteChunk(png, "PLTE", palette);
		}

		if ( paletteAlpha != null )
		{
			WriteChunk(png, "tRNS", paletteAlpha);
		}

		// an unknown ancillary chunk that has to be skipped
		WriteChunk(png, "tEXt", [65, 0, 66]);

		var data = compressed.ToArray();
		var chunkSize = ( int ) Math.Ceiling(data.Length / ( double ) idatChunks);
		for ( var offset = 0; offset < data.Length; offset += chunkSize )
		{
			var length = Math.Min(chunkSize, data.Length - offset);
			WriteChunk(png, "IDAT", data.AsSpan(offset, length).ToArray());
		}

		if ( addIend )
		{
			WriteChunk(png, "IEND", []);
		}

		return png.ToArray();
	}

	private static int Paeth(int a, int b, int c)
	{
		var p = a + b - c;
		var pa = Math.Abs(p - a);
		var pb = Math.Abs(p - b);
		var pc = Math.Abs(p - c);
		if ( pa <= pb && pa <= pc )
		{
			return a;
		}

		return pb <= pc ? b : c;
	}

	private static void WriteInt(byte[] target, int offset, int value)
	{
		target[offset] = ( byte ) ( value >> 24 );
		target[offset + 1] = ( byte ) ( value >> 16 );
		target[offset + 2] = ( byte ) ( value >> 8 );
		target[offset + 3] = ( byte ) value;
	}

	private static void WriteChunk(Stream stream, string type, byte[] data)
	{
		var length = new byte[4];
		WriteInt(length, 0, data.Length);
		stream.Write(length);
		stream.Write(System.Text.Encoding.ASCII.GetBytes(type));
		stream.Write(data);
		// the reader skips the crc
		stream.Write([0, 0, 0, 0]);
	}

	/// <summary>
	///     Non uniform RGB data so wrong unfiltering shows up
	/// </summary>
	private static byte[] RgbPattern(int width, int height)
	{
		var bytes = new byte[width * height * 3];
		for ( var i = 0; i < bytes.Length; i++ )
		{
			bytes[i] = ( byte ) ( i * 37 % 256 );
		}

		return bytes;
	}

	private static SKBitmap? Decode(byte[] png, int factor)
	{
		using var stream = new MemoryStream(png);
		return PngDownscaler.TryDecode(stream, factor);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(4)]
	public void TryDecode_Rgb8_AllFilters_FactorOne_ExactPixels(int filter)
	{
		const int width = 7;
		const int height = 5;
		var pixels = RgbPattern(width, height);
		using var result = Decode(CreatePng(width, height, 8, 2, pixels, filter), 1);

		Assert.IsNotNull(result);
		Assert.AreEqual(width, result.Width);
		Assert.AreEqual(height, result.Height);
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				var i = ( y * width + x ) * 3;
				Assert.AreEqual(new SKColor(pixels[i], pixels[i + 1], pixels[i + 2]),
					result.GetPixel(x, y), $"{x},{y} filter {filter}");
			}
		}
	}

	[TestMethod]
	public void TryDecode_Rgb8_Factor2_AveragesBlocks_AndHandlesPartialEdgeBlocks()
	{
		// 5 x 3 with factor 2 => 3 x 2, the last column and last row are partial blocks
		const int width = 5;
		const int height = 3;
		var pixels = RgbPattern(width, height);
		using var result = Decode(CreatePng(width, height, 8, 2, pixels), 2);

		Assert.IsNotNull(result);
		Assert.AreEqual(3, result.Width);
		Assert.AreEqual(2, result.Height);

		for ( var oy = 0; oy < 2; oy++ )
		{
			for ( var ox = 0; ox < 3; ox++ )
			{
				var expected = new int[3];
				var count = 0;
				for ( var y = oy * 2; y < Math.Min(height, oy * 2 + 2); y++ )
				{
					for ( var x = ox * 2; x < Math.Min(width, ox * 2 + 2); x++ )
					{
						for ( var c = 0; c < 3; c++ )
						{
							expected[c] += pixels[( y * width + x ) * 3 + c];
						}

						count++;
					}
				}

				var actual = result.GetPixel(ox, oy);
				Assert.AreEqual(( expected[0] + count / 2 ) / count, actual.Red, $"r {ox},{oy}");
				Assert.AreEqual(( expected[1] + count / 2 ) / count, actual.Green, $"g {ox},{oy}");
				Assert.AreEqual(( expected[2] + count / 2 ) / count, actual.Blue, $"b {ox},{oy}");
			}
		}
	}

	[TestMethod]
	public void TryDecode_Gray8()
	{
		using var result = Decode(CreatePng(2, 1, 8, 0, [10, 200]), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(10, 10, 10), result.GetPixel(0, 0));
		Assert.AreEqual(new SKColor(200, 200, 200), result.GetPixel(1, 0));
	}

	[TestMethod]
	public void TryDecode_GrayAlpha8()
	{
		using var result = Decode(CreatePng(2, 1, 8, 4, [100, 255, 100, 0]), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(100, 100, 100, 255), result.GetPixel(0, 0));
		Assert.AreEqual(0, result.GetPixel(1, 0).Alpha);
	}

	[TestMethod]
	public void TryDecode_Rgba8_Opaque_And_HalfTransparent()
	{
		using var result = Decode(
			CreatePng(2, 1, 8, 6, [255, 0, 0, 255, 0, 0, 255, 128]), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(255, 0, 0, 255), result.GetPixel(0, 0));
		var half = result.GetPixel(1, 0);
		Assert.AreEqual(128, half.Alpha);
		Assert.AreEqual(255, half.Blue);
		Assert.AreEqual(0, half.Red);
	}

	[TestMethod]
	public void TryDecode_Rgba8_Factor2_MixesTransparentAndOpaque_Premultiplied()
	{
		// opaque red + fully transparent (colour is ignored when premultiplied)
		using var result = Decode(
			CreatePng(2, 1, 8, 6, [255, 0, 0, 255, 0, 255, 0, 0]), 2);
		Assert.IsNotNull(result);
		Assert.AreEqual(1, result.Width);
		var pixel = result.GetPixel(0, 0);
		Assert.AreEqual(128, pixel.Alpha);
		Assert.AreEqual(255, pixel.Red, "unpremultiplied colour stays red");
		Assert.AreEqual(0, pixel.Green);
	}

	[TestMethod]
	public void TryDecode_Rgba8_Factor2_TransparentPixelColorDoesNotLeakIn()
	{
		// the colour of the transparent pixel (200) must not influence the result (100)
		using var result = Decode(
			CreatePng(2, 1, 8, 6, [100, 0, 0, 255, 200, 0, 0, 0]), 2);
		Assert.IsNotNull(result);
		var pixel = result.GetPixel(0, 0);
		Assert.AreEqual(128, pixel.Alpha);
		Assert.IsLessThanOrEqualTo(2, Math.Abs(pixel.Red - 100), $"red was {pixel.Red}");
	}

	[TestMethod]
	public void TryDecode_Palette8_WithTransparency()
	{
		byte[] palette = [255, 0, 0, 0, 255, 0];
		byte[] alpha = [255, 0];
		using var result = Decode(
			CreatePng(2, 1, 8, 3, [0, 1], palette: palette, paletteAlpha: alpha), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(255, 0, 0), result.GetPixel(0, 0));
		Assert.AreEqual(0, result.GetPixel(1, 0).Alpha);
	}

	[TestMethod]
	public void TryDecode_Palette8_WithoutTransparency_IsOpaque()
	{
		byte[] palette = [0, 0, 255];
		using var result = Decode(CreatePng(1, 1, 8, 3, [0], palette: palette), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(0, 0, 255), result.GetPixel(0, 0));
	}

	[TestMethod]
	public void TryDecode_Rgb16_UsesHighByte()
	{
		// 16 bit samples: 0x12 0x34, 0xAB 0xCD, 0xFF 0x00
		using var result = Decode(CreatePng(1, 1, 16, 2, [0x12, 0x34, 0xAB, 0xCD, 0xFF, 0x00]), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(0x12, 0xAB, 0xFF), result.GetPixel(0, 0));
	}

	[TestMethod]
	public void TryDecode_MultipleIdatChunks()
	{
		const int width = 40;
		const int height = 30;
		var pixels = RgbPattern(width, height);
		using var result = Decode(CreatePng(width, height, 8, 2, pixels, 4, idatChunks: 7), 1);

		Assert.IsNotNull(result);
		var last = ( ( height - 1 ) * width + width - 1 ) * 3;
		Assert.AreEqual(new SKColor(pixels[last], pixels[last + 1], pixels[last + 2]),
			result.GetPixel(width - 1, height - 1));
	}

	[TestMethod]
	public void TryDecode_Interlaced_ReturnsNull()
	{
		var png = CreatePng(2, 2, 8, 2, RgbPattern(2, 2), interlace: 1);
		Assert.IsNull(Decode(png, 1));
	}

	[TestMethod]
	[DataRow(4, 0)] // low bit depth
	[DataRow(1, 3)]
	public void TryDecode_UnsupportedBitDepth_ReturnsNull(int bitDepth, int colorType)
	{
		var png = CreatePng(8, 1, 8, colorType == 3 ? 3 : 0, new byte[8],
			palette: [0, 0, 0]);
		// patch the bit depth in the IHDR (signature 8 + length 4 + type 4 + 8 bytes)
		png[24] = ( byte ) bitDepth;
		Assert.IsNull(Decode(png, 1));
	}

	[TestMethod]
	public void TryDecode_PaletteWithoutPlteChunk_ReturnsNull()
	{
		Assert.IsNull(Decode(CreatePng(1, 1, 8, 3, [0]), 1), "no PLTE chunk");
	}

	[TestMethod]
	public void TryDecode_InvalidColorType_ReturnsNull()
	{
		var png = CreatePng(1, 1, 8, 2, [1, 2, 3]);
		png[25] = 5; // colour type 5 does not exist
		Assert.IsNull(Decode(png, 1));
	}

	[TestMethod]
	public void TryDecode_NotAPng_ReturnsNull()
	{
		Assert.IsNull(Decode([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12], 1));
	}

	[TestMethod]
	public void TryDecode_TooShort_ReturnsNull()
	{
		Assert.IsNull(Decode([137, 80], 1));
	}

	[TestMethod]
	public void TryDecode_IendBeforeIdat_ReturnsNull()
	{
		var png = new MemoryStream();
		png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
		var ihdr = new byte[13];
		WriteInt(ihdr, 0, 1);
		WriteInt(ihdr, 4, 1);
		ihdr[8] = 8;
		ihdr[9] = 2;
		WriteChunk(png, "IHDR", ihdr);
		WriteChunk(png, "IEND", []);
		Assert.IsNull(Decode(png.ToArray(), 1));
	}

	[TestMethod]
	public void TryDecode_TruncatedImageData_ReturnsNull()
	{
		var png = CreatePng(50, 50, 8, 2, RgbPattern(50, 50), 1);
		var truncated = png.AsSpan(0, png.Length / 2).ToArray();
		Assert.IsNull(Decode(truncated, 1));
	}

	[TestMethod]
	public void TryDecode_MissingRows_ReturnsNull()
	{
		// header says 4 rows but the data only has 2
		var png = CreatePng(2, 2, 8, 2, RgbPattern(2, 2));
		png[23] = 4; // IHDR data starts at 16: width 16-19, height 20-23
		Assert.IsNull(Decode(png, 1));
	}

	[TestMethod]
	public void TryDecode_UnknownFilterType_ReturnsNull()
	{
		var png = CreatePng(2, 1, 8, 2, RgbPattern(2, 1), 9);
		Assert.IsNull(Decode(png, 1));
	}

	[TestMethod]
	public void TryDecode_Factor_DoesNotLeakStateBetweenBlocks()
	{
		// 4 rows with factor 2, first block black and second block white
		var pixels = new List<byte>();
		for ( var y = 0; y < 4; y++ )
		{
			for ( var x = 0; x < 2; x++ )
			{
				var value = ( byte ) ( y < 2 ? 0 : 255 );
				pixels.AddRange([value, value, value]);
			}
		}

		using var result = Decode(CreatePng(2, 4, 8, 2, pixels.ToArray()), 2);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(0, 0, 0), result.GetPixel(0, 0));
		Assert.AreEqual(new SKColor(255, 255, 255), result.GetPixel(0, 1));
	}

	[TestMethod]
	public void TryDecode_Palette8_AlphaTableShorterThanIndex_IsOpaque()
	{
		byte[] palette = [255, 0, 0, 0, 255, 0];
		using var result = Decode(
			CreatePng(2, 1, 8, 3, [0, 1], palette: palette, paletteAlpha: [10]), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(10, result.GetPixel(0, 0).Alpha);
		Assert.AreEqual(255, result.GetPixel(1, 0).Alpha);
	}

	[TestMethod]
	public void TryDecode_Gray16_UsesHighByte()
	{
		using var result = Decode(CreatePng(1, 1, 16, 0, [0x80, 0xFF]), 1);
		Assert.IsNotNull(result);
		Assert.AreEqual(new SKColor(0x80, 0x80, 0x80), result.GetPixel(0, 0));
	}

	[TestMethod]
	public void IdatStream_UnsupportedMembers()
	{
		using var inner = new MemoryStream([1, 2, 3]);
		using var stream = new PngDownscaler.IdatStream(inner, 3);

		Assert.IsTrue(stream.CanRead);
		Assert.IsFalse(stream.CanSeek);
		Assert.IsFalse(stream.CanWrite);
		stream.Flush();
		Assert.Throws<NotSupportedException>(() => _ = stream.Length);
		Assert.Throws<NotSupportedException>(() => _ = stream.Position);
		Assert.Throws<NotSupportedException>(() => stream.Position = 1);
		Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
		Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
		Assert.Throws<NotSupportedException>(() => stream.Write([1], 0, 1));
	}

	[TestMethod]
	public void IdatStream_NextChunkIsNotIdat_EndOfData()
	{
		var data = new MemoryStream();
		data.Write([1, 2]);
		WriteChunk(data, "IEND", []);
		data.Position = 0;
		using var stream = new PngDownscaler.IdatStream(data, 2);
		var buffer = new byte[10];
		Assert.AreEqual(2, stream.Read(buffer, 0, 10));
		Assert.AreEqual(0, stream.Read(buffer, 0, 10));
	}

	[TestMethod]
	[DataRow(16, 0)] // width
	[DataRow(20, 0)] // height
	public void TryDecode_ZeroWidthOrHeight_ReturnsNull(int offset, int value)
	{
		var png = CreatePng(1, 1, 8, 2, [1, 2, 3]);
		png[offset + 3] = ( byte ) value;
		Assert.IsNull(Decode(png, 1));
	}

	[TestMethod]
	public void TryDecode_Palette16Bit_ReturnsNull()
	{
		var png = CreatePng(1, 1, 8, 3, [0], palette: [0, 0, 0]);
		png[24] = 16;
		Assert.IsNull(Decode(png, 1));
	}
}
