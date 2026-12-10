using System;
using System.IO;
using System.IO.Compression;
using SkiaSharp;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Skia;

/// <summary>
///     Minimal streaming PNG reader that box-averages factor x factor pixels while reading,
///     so a huge PNG never needs a full size bitmap in memory (the Skia PNG codec has no
///     scaled, subset or scanline decoding). Supports non-interlaced 8/16 bit gray, RGB, palette,
///     gray+alpha and RGBA; anything else returns null so the caller can fall back.
/// </summary>
internal static class PngDownscaler
{
	private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

	public static SKBitmap? TryDecode(Stream stream, int factor)
	{
		try
		{
			return Decode(stream, factor);
		}
		catch ( Exception exception ) when ( exception is InvalidDataException or EndOfStreamException
			or IOException )
		{
			return null;
		}
	}

	private sealed class PngInfo
	{
		public int Width;
		public int Height;
		public int BitDepth;
		public int ColorType = -1;
		public int Interlace;
		public byte[]? Palette;
		public byte[]? PaletteAlpha;
		public int FirstIdatLength;

		public int Channels => ColorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
		public int Step => BitDepth / 8;
		public int BytesPerPixel => Channels * Step;

		public bool IsSupported => Channels != 0 && Interlace == 0 && Width > 0 && Height > 0 &&
								   BitDepth is 8 or 16 &&
								   ( ColorType != 3 || ( BitDepth == 8 && Palette != null ) );
	}

	private static SKBitmap? Decode(Stream stream, int factor)
	{
		var info = ReadHeader(stream);
		if ( info == null || !info.IsSupported )
		{
			return null;
		}

		var outWidth = ( info.Width + factor - 1 ) / factor;
		var outHeight = ( info.Height + factor - 1 ) / factor;
		var result = new SKBitmap(new SKImageInfo(outWidth, outHeight,
			SKImageInfo.PlatformColorType, SKAlphaType.Premul));

		try
		{
			using var zlib = new ZLibStream(new IdatStream(stream, info.FirstIdatLength),
				CompressionMode.Decompress);
			DecodeRows(zlib, info, factor, result);
		}
		catch
		{
			result.Dispose();
			throw;
		}

		return result;
	}

	/// <summary>
	///     Reads the chunks up to the first IDAT, null when there is no image data
	/// </summary>
	private static PngInfo? ReadHeader(Stream stream)
	{
		Span<byte> signature = stackalloc byte[8];
		stream.ReadExactly(signature);
		if ( !signature.SequenceEqual(Signature) )
		{
			return null;
		}

		var info = new PngInfo();
		while ( info.FirstIdatLength == 0 )
		{
			var length = ReadInt32(stream);
			switch ( ReadType(stream) )
			{
				case "IHDR":
					var ihdr = ReadChunkData(stream, length);
					info.Width = ToInt32(ihdr, 0);
					info.Height = ToInt32(ihdr, 4);
					info.BitDepth = ihdr[8];
					info.ColorType = ihdr[9];
					info.Interlace = ihdr[12];
					break;
				case "PLTE":
					info.Palette = ReadChunkData(stream, length);
					break;
				case "tRNS":
					info.PaletteAlpha = ReadChunkData(stream, length);
					break;
				case "IDAT":
					info.FirstIdatLength = length;
					break;
				case "IEND":
					return null;
				default:
					stream.Seek(length + 4L, SeekOrigin.Current);
					break;
			}
		}

		return info;
	}

	private static byte[] ReadChunkData(Stream stream, int length)
	{
		var data = new byte[length];
		stream.ReadExactly(data);
		stream.Seek(4, SeekOrigin.Current); // crc
		return data;
	}

	private static void DecodeRows(Stream zlib, PngInfo info, int factor, SKBitmap result)
	{
		var rowLength = info.Width * info.BytesPerPixel;
		var previous = new byte[rowLength];
		var current = new byte[rowLength];
		var sums = new int[result.Width * 4]; // premultiplied r,g,b and alpha
		var outRow = new byte[result.Width * 4];
		var rowsInBlock = 0;
		var outY = 0;

		for ( var y = 0; y < info.Height; y++ )
		{
			var filter = zlib.ReadByte();
			if ( filter < 0 )
			{
				throw new EndOfStreamException();
			}

			zlib.ReadExactly(current);
			Unfilter(filter, current, previous, info.BytesPerPixel);
			AccumulateRow(current, info, factor, sums);
			( previous, current ) = ( current, previous );

			rowsInBlock++;
			if ( rowsInBlock < factor && y < info.Height - 1 )
			{
				continue;
			}

			AverageBlockRow(sums, info.Width, factor, rowsInBlock, outRow);
			System.Runtime.InteropServices.Marshal.Copy(outRow, 0,
				result.GetPixels() + outY * result.RowBytes, outRow.Length);
			outY++;
			rowsInBlock = 0;
			Array.Clear(sums);
		}
	}

	private static void AccumulateRow(byte[] row, PngInfo info, int factor, int[] sums)
	{
		for ( var x = 0; x < info.Width; x++ )
		{
			ReadPixel(row, x * info.BytesPerPixel, info, out var r, out var g, out var b,
				out var a);
			var s = x / factor * 4;
			sums[s] += r * a / 255;
			sums[s + 1] += g * a / 255;
			sums[s + 2] += b * a / 255;
			sums[s + 3] += a;
		}
	}

	private static void ReadPixel(byte[] row, int o, PngInfo info, out int r, out int g,
		out int b, out int a)
	{
		var step = info.Step;
		a = 255;
		switch ( info.ColorType )
		{
			case 0:
				r = g = b = row[o];
				break;
			case 2:
				r = row[o];
				g = row[o + step];
				b = row[o + 2 * step];
				break;
			case 3:
				var index = row[o];
				r = info.Palette![index * 3];
				g = info.Palette[index * 3 + 1];
				b = info.Palette[index * 3 + 2];
				if ( info.PaletteAlpha != null && index < info.PaletteAlpha.Length )
				{
					a = info.PaletteAlpha[index];
				}

				break;
			case 4:
				r = g = b = row[o];
				a = row[o + step];
				break;
			default:
				r = row[o];
				g = row[o + step];
				b = row[o + 2 * step];
				a = row[o + 3 * step];
				break;
		}
	}

	private static void AverageBlockRow(int[] sums, int width, int factor, int rowsInBlock,
		byte[] outRow)
	{
		// byte position of red within a pixel, depends on the platform colour type
		var redIndex = SKImageInfo.PlatformColorType == SKColorType.Bgra8888 ? 2 : 0;
		for ( var ox = 0; ox < sums.Length / 4; ox++ )
		{
			// the last column or row block can be smaller
			var count = Math.Min(factor, width - ox * factor) * rowsInBlock;
			var rAvg = ( byte ) ( ( sums[ox * 4] + count / 2 ) / count );
			var gAvg = ( byte ) ( ( sums[ox * 4 + 1] + count / 2 ) / count );
			var bAvg = ( byte ) ( ( sums[ox * 4 + 2] + count / 2 ) / count );
			outRow[ox * 4 + redIndex] = rAvg;
			outRow[ox * 4 + 1] = gAvg;
			outRow[ox * 4 + 2 - redIndex] = bAvg;
			outRow[ox * 4 + 3] = ( byte ) ( ( sums[ox * 4 + 3] + count / 2 ) / count );
		}
	}

	private static void Unfilter(int filter, byte[] row, byte[] previous, int bpp)
	{
		for ( var i = 0; i < row.Length; i++ )
		{
			var left = i >= bpp ? row[i - bpp] : 0;
			var up = previous[i];
			var upLeft = i >= bpp ? previous[i - bpp] : 0;
			row[i] = ( byte ) ( row[i] + filter switch
			{
				0 => 0,
				1 => left,
				2 => up,
				3 => ( left + up ) / 2,
				4 => Paeth(left, up, upLeft),
				_ => throw new InvalidDataException("Unknown PNG filter")
			} );
		}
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

	private static int ToInt32(byte[] data, int offset)
	{
		return data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 |
			   data[offset + 3];
	}

	private static int ReadInt32(Stream stream)
	{
		var buffer = new byte[4];
		stream.ReadExactly(buffer);
		return ToInt32(buffer, 0);
	}

	private static string ReadType(Stream stream)
	{
		var buffer = new byte[4];
		stream.ReadExactly(buffer);
		return System.Text.Encoding.ASCII.GetString(buffer);
	}

	/// <summary>
	///     Concatenates the data of consecutive IDAT chunks into one stream
	/// </summary>
	internal sealed class IdatStream(Stream stream, int firstLength) : Stream
	{
		private int _remaining = firstLength;

		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			while ( _remaining == 0 )
			{
				stream.Seek(4, SeekOrigin.Current); // crc of the previous chunk
				var length = ReadInt32(stream);
				if ( ReadType(stream) != "IDAT" )
				{
					return 0;
				}

				_remaining = length;
			}

			var read = stream.Read(buffer, offset, Math.Min(count, _remaining));
			_remaining -= read;
			return read;
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException();
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}
	}
}
