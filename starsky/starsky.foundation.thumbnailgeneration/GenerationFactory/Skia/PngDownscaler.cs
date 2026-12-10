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

	private static SKBitmap? Decode(Stream stream, int factor)
	{
		Span<byte> header = stackalloc byte[8];
		stream.ReadExactly(header);
		if ( !header.SequenceEqual(Signature) )
		{
			return null;
		}

		int width = 0, height = 0, bitDepth = 0, colorType = -1, interlace = 0;
		byte[]? palette = null;
		byte[]? paletteAlpha = null;
		var idatLength = 0;
		while ( idatLength == 0 )
		{
			var length = ReadInt32(stream);
			var type = ReadType(stream);
			switch ( type )
			{
				case "IHDR":
					var ihdr = new byte[length];
					stream.ReadExactly(ihdr);
					width = ToInt32(ihdr, 0);
					height = ToInt32(ihdr, 4);
					bitDepth = ihdr[8];
					colorType = ihdr[9];
					interlace = ihdr[12];
					stream.Seek(4, SeekOrigin.Current); // crc
					break;
				case "PLTE":
					palette = new byte[length];
					stream.ReadExactly(palette);
					stream.Seek(4, SeekOrigin.Current);
					break;
				case "tRNS":
					paletteAlpha = new byte[length];
					stream.ReadExactly(paletteAlpha);
					stream.Seek(4, SeekOrigin.Current);
					break;
				case "IDAT":
					idatLength = length;
					break;
				case "IEND":
					return null;
				default:
					stream.Seek(length + 4L, SeekOrigin.Current);
					break;
			}
		}

		var channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
		if ( channels == 0 || interlace != 0 || width <= 0 || height <= 0 ||
			 bitDepth is not ( 8 or 16 ) || ( colorType == 3 && ( bitDepth != 8 || palette == null ) ) )
		{
			return null;
		}

		var step = bitDepth / 8;
		var bytesPerPixel = channels * step;
		var rowLength = width * bytesPerPixel;

		var outWidth = ( width + factor - 1 ) / factor;
		var outHeight = ( height + factor - 1 ) / factor;
		var colorOrderBgra = SKImageInfo.PlatformColorType == SKColorType.Bgra8888;
		var result = new SKBitmap(new SKImageInfo(outWidth, outHeight,
			SKImageInfo.PlatformColorType, SKAlphaType.Premul));

		try
		{
			using var zlib = new ZLibStream(new IdatStream(stream, idatLength), CompressionMode.Decompress);
			var previous = new byte[rowLength];
			var current = new byte[rowLength];
			var sums = new int[outWidth * 4]; // premultiplied r,g,b and alpha
			var outRow = new byte[outWidth * 4];
			var rowsInBlock = 0;
			var outY = 0;

			for ( var y = 0; y < height; y++ )
			{
				var filter = zlib.ReadByte();
				if ( filter < 0 )
				{
					throw new EndOfStreamException();
				}

				zlib.ReadExactly(current);
				Unfilter(filter, current, previous, bytesPerPixel);

				for ( var x = 0; x < width; x++ )
				{
					var o = x * bytesPerPixel;
					int r, g, b, a = 255;
					switch ( colorType )
					{
						case 0:
							r = g = b = current[o];
							break;
						case 2:
							r = current[o];
							g = current[o + step];
							b = current[o + 2 * step];
							break;
						case 3:
							var index = current[o];
							r = palette![index * 3];
							g = palette[index * 3 + 1];
							b = palette[index * 3 + 2];
							if ( paletteAlpha != null && index < paletteAlpha.Length )
							{
								a = paletteAlpha[index];
							}

							break;
						case 4:
							r = g = b = current[o];
							a = current[o + step];
							break;
						default:
							r = current[o];
							g = current[o + step];
							b = current[o + 2 * step];
							a = current[o + 3 * step];
							break;
					}

					var s = x / factor * 4;
					sums[s] += r * a / 255;
					sums[s + 1] += g * a / 255;
					sums[s + 2] += b * a / 255;
					sums[s + 3] += a;
				}

				( previous, current ) = ( current, previous );
				rowsInBlock++;
				if ( rowsInBlock < factor && y < height - 1 )
				{
					continue;
				}

				for ( var ox = 0; ox < outWidth; ox++ )
				{
					// the last column or row block can be smaller
					var count = Math.Min(factor, width - ox * factor) * rowsInBlock;
					var rAvg = ( byte ) ( ( sums[ox * 4] + count / 2 ) / count );
					var gAvg = ( byte ) ( ( sums[ox * 4 + 1] + count / 2 ) / count );
					var bAvg = ( byte ) ( ( sums[ox * 4 + 2] + count / 2 ) / count );
					outRow[ox * 4] = colorOrderBgra ? bAvg : rAvg;
					outRow[ox * 4 + 1] = gAvg;
					outRow[ox * 4 + 2] = colorOrderBgra ? rAvg : bAvg;
					outRow[ox * 4 + 3] = ( byte ) ( ( sums[ox * 4 + 3] + count / 2 ) / count );
				}

				System.Runtime.InteropServices.Marshal.Copy(outRow, 0,
					result.GetPixels() + outY * result.RowBytes, outRow.Length);
				outY++;
				rowsInBlock = 0;
				Array.Clear(sums);
			}
		}
		catch
		{
			result.Dispose();
			throw;
		}

		return result;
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
	private sealed class IdatStream(Stream stream, int firstLength) : Stream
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
