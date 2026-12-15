using System;
using System.IO;
using System.Threading.Tasks;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;
using starsky.foundation.rawdecode.Tiff;

namespace starsky.foundation.rawdecode.Decoders;

/// <summary>
///     Panasonic RW2. The file is a TIFF with a different version number (0x55) whose IFD0 uses
///     Panasonic specific tags. RawFormat 2-4 (all Lumix bodies up to roughly 2017) uses a
///     14 pixel group bit stream; RawFormat 6 (S1/S1R, GH5 II, ...) stores 16 byte blocks with a
///     similar predictor. RawFormat 5, 7 and 8 (GH5S, pixel shift, tiled GH6/S5 II) are not supported.
/// </summary>
internal static class Rw2Decoder
{
	private const ushort TagWidth = 0x02;
	private const ushort TagHeight = 0x03;
	private const ushort TagTop = 0x04;
	private const ushort TagLeft = 0x05;
	private const ushort TagBottom = 0x06;
	private const ushort TagRight = 0x07;
	private const ushort TagCfa = 0x09;
	private const ushort TagBits = 0x0a;
	private const ushort TagLimitRed = 0x0e;
	private const ushort TagLimitGreen = 0x0f;
	private const ushort TagLimitBlue = 0x10;
	private const ushort TagBalanceRed = 0x11;
	private const ushort TagBalanceBlue = 0x12;
	private const ushort TagBlackRed = 0x1c;
	private const ushort TagBlackGreen = 0x1d;
	private const ushort TagBlackBlue = 0x1e;
	private const ushort TagWbRed = 0x24;
	private const ushort TagWbGreen = 0x25;
	private const ushort TagWbBlue = 0x26;
	private const ushort TagRawFormat = 0x2d;
	private const ushort TagStripOffset = 0x111;
	private const ushort TagOrientation = 0x112;
	private const ushort TagStripBytes = 0x117;
	private const ushort TagRawOffset = 0x118;

	/// <summary>Where the 0x4000 byte window of the old bit reader starts within the stream</summary>
	private const int LegacyRotation = 0x2008;

	public static bool IsRw2(byte[] data) =>
		data.Length > 16 && data[0] == 'I' && data[1] == 'I' && data[2] == 0x55 && data[3] == 0;

	public static RawImage Decode(byte[] data)
	{
		if ( !IsRw2(data) )
		{
			throw new InvalidDataException("Not a Panasonic RW2 file");
		}

		var tiff = new TiffReader(data, true);
		var ifd = tiff.ReadIfdAt(tiff.U32(4));
		var width = ( int ) ifd.UInt(TagWidth, 0);
		var height = ( int ) ifd.UInt(TagHeight, 0);
		if ( width < 16 || height < 16 )
		{
			throw new InvalidDataException("Implausible RW2 dimensions");
		}

		RawLimits.CheckImage(width, height, 1, data.Length);

		var format = ( int ) ifd.UInt(TagRawFormat, 0);
		var bits = ( int ) Math.Clamp(ifd.UInt(TagBits, 12), 8, 16);
		var offset = ifd.UInt(TagRawOffset, 0);
		if ( offset == 0 )
		{
			offset = ifd.UInt(TagStripOffset, 0);
		}

		if ( offset == 0 || offset >= data.Length )
		{
			throw new InvalidDataException("RW2 without raw data");
		}

		var size = ifd.UInt(TagStripBytes, 0);
		if ( size == 0 || offset + ( long ) size > data.Length )
		{
			size = ( uint ) ( data.Length - offset );
		}

		ushort[] mosaic;
		switch ( format )
		{
			case <= 4:
				mosaic = DecodeLegacy(data, ( int ) offset, width, height);
				break;
			case 6:
				mosaic = DecodeBlocks(data, ( int ) offset, size, width, height, bits);
				break;
			default:
				throw new NotSupportedException(
					$"Panasonic RawFormat {format} (GH5S, pixel shift, GH6 and newer) is not supported");
		}

		var cfa = ReadCfa(ifd);
		var addBlack = format == 4 ? 15 : 0;
		var black = new uint[]
		{
			(uint) ( ifd.UInt(TagBlackRed, 0) + addBlack ), (uint) ( ifd.UInt(TagBlackGreen, 0) + addBlack ),
			(uint) ( ifd.UInt(TagBlackBlue, 0) + addBlack )
		};

		var raw = new RawImage
		{
			Make = ifd.Ascii(271) ?? "Panasonic",
			Model = ifd.Ascii(272) ?? string.Empty,
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = BlackPerCell(cfa, black),
			WhiteLevel = ReadWhite(ifd, bits, black),
			AsShotNeutral = ReadNeutral(ifd),
			Orientation = ( int ) Math.Clamp(ifd.UInt(TagOrientation, 1), 1, 8)
		};
		return CropToActive(raw, ifd, black);
	}

	/// <summary>
	///     The optically active area: drops the masked border pixels. The aspect ratio the user
	///     picked on the camera (tags 0x2f-0x32) is deliberately ignored, like LibRaw and macOS do,
	///     so a 1:1 shot still keeps the full sensor.
	/// </summary>
	private static RawImage CropToActive(RawImage raw, TiffIfd ifd, uint[] black)
	{
		if ( !TryRect(ifd, TagTop, TagLeft, TagBottom, TagRight, raw, out var r) )
		{
			return raw;
		}

		var (mosaic, cfa) = MosaicCrop.Crop(raw.Mosaic, raw.Width, raw.CfaPattern, r.left, r.top,
			r.width, r.height);
		return new RawImage
		{
			Make = raw.Make,
			Model = raw.Model,
			Width = r.width,
			Height = r.height,
			Mosaic = mosaic,
			CfaPattern = cfa,
			BlackLevel = BlackPerCell(cfa, black),
			WhiteLevel = raw.WhiteLevel,
			AsShotNeutral = raw.AsShotNeutral,
			Orientation = raw.Orientation
		};
	}

	private static bool TryRect(TiffIfd ifd, ushort topTag, ushort leftTag, ushort bottomTag,
		ushort rightTag, RawImage raw, out (int left, int top, int width, int height) rect)
	{
		rect = default;
		if ( !ifd.Has(bottomTag) || !ifd.Has(rightTag) )
		{
			return false;
		}

		int top = ( int ) ifd.UInt(topTag, 0), left = ( int ) ifd.UInt(leftTag, 0);
		int bottom = ( int ) ifd.UInt(bottomTag, 0), right = ( int ) ifd.UInt(rightTag, 0);
		var w = right - left;
		var h = bottom - top;
		if ( !MosaicCrop.IsSmallerWindow(left, top, w, h, raw.Width, raw.Height, 16) )
		{
			return false;
		}

		rect = (left, top, w, h);
		return true;
	}

	private static double[] BlackPerCell(byte[] cfa, uint[] blackRgb)
	{
		var result = new double[cfa.Length];
		for ( var i = 0; i < cfa.Length; i++ )
		{
			result[i] = blackRgb[cfa[i]];
		}

		return result;
	}

	/// <summary>Panasonic stores the pattern as 1=RGGB, 2=GRBG, 3=GBRG, 4=BGGR</summary>
	private static byte[] ReadCfa(TiffIfd ifd) => ifd.UInt(TagCfa, 1) switch
	{
		1 => [0, 1, 1, 2],
		2 => [1, 0, 2, 1],
		3 => [1, 2, 0, 1],
		4 => [2, 1, 1, 0],
		_ => throw new InvalidDataException("Unknown Panasonic CFA pattern")
	};

	/// <summary>
	///     Highest value that is still linear. Panasonic reports the usable limit per channel, which
	///     can exceed what the stored bit depth holds (a DMC-GF1 claims 14 bit but stores 12), so the
	///     bit depth caps it.
	/// </summary>
	private static double ReadWhite(TiffIfd ifd, int bits, uint[] black)
	{
		var nominal = ( 1 << ( bits >= 14 ? 14 : 12 ) ) - 1;
		var limit = uint.MaxValue;
		foreach ( var tag in new[] { TagLimitRed, TagLimitGreen, TagLimitBlue } )
		{
			var v = ifd.UInt(tag, 0);
			if ( v == 0 )
			{
				continue;
			}

			// The nominal maximum itself is reported although the last values are not linear
			v = v switch { 16383 => 16319, 4095 => 4079, _ => v };
			limit = Math.Min(limit, v);
		}

		var minBlack = Math.Min(black[0], Math.Min(black[1], black[2]));
		return limit == uint.MaxValue || limit <= minBlack + 64 ? nominal : Math.Min(limit, nominal);
	}

	private static double[]? ReadNeutral(TiffIfd ifd)
	{
		double r = ifd.UInt(TagWbRed, 0), g = ifd.UInt(TagWbGreen, 0), b = ifd.UInt(TagWbBlue, 0);
		if ( r > 0 && g > 0 && b > 0 )
		{
			return [g / r, 1, g / b];
		}

		// Older bodies: red and blue gain relative to a green of 256
		double red = ifd.UInt(TagBalanceRed, 0), blue = ifd.UInt(TagBalanceBlue, 0);
		return red > 0 && blue > 0 ? [256 / red, 1, 256 / blue] : null;
	}

	/// <summary>
	///     14 pixel groups per row with an adaptive predictor. The bit reader reads backwards
	///     through 0x4000 byte pages that start at a fixed rotation of the stream.
	/// </summary>
	private static ushort[] DecodeLegacy(byte[] data, int offset, int width, int height)
	{
		var mosaic = new ushort[width * height];
		var bits = new LegacyBitReader(data, offset);
		var shift = 0;
		Span<int> pred = stackalloc int[2];
		Span<int> nonZero = stackalloc int[2];
		for ( var row = 0; row < height; row++ )
		{
			RawDeadline.Check();
			for ( var col = 0; col < width; col++ )
			{
				var i = col % 14;
				if ( i == 0 )
				{
					pred.Clear();
					nonZero.Clear();
				}

				if ( i % 3 == 2 )
				{
					shift = 4 >> ( 3 - ( int ) bits.Read(2) );
				}

				StepLegacy(bits, i, shift, pred, nonZero);
				mosaic[( row * width ) + col] = ( ushort ) pred[col & 1];
			}
		}

		return mosaic;
	}

	/// <summary>Updates the predictor of the pixel's parity from the next bits of the stream</summary>
	private static void StepLegacy(LegacyBitReader bits, int i, int shift, Span<int> pred,
		Span<int> nonZero)
	{
		var odd = i & 1;
		if ( nonZero[odd] == 0 )
		{
			nonZero[odd] = ( int ) bits.Read(8);
			if ( nonZero[odd] != 0 || i > 11 )
			{
				pred[odd] = ( nonZero[odd] << 4 ) | ( int ) bits.Read(4);
			}

			return;
		}

		var delta = ( int ) bits.Read(8);
		if ( delta == 0 )
		{
			return;
		}

		pred[odd] -= 0x80 << shift;
		if ( pred[odd] < 0 || shift == 4 )
		{
			pred[odd] &= ( 1 << shift ) - 1;
		}

		pred[odd] += delta << shift;
	}

	private sealed class LegacyBitReader(byte[] data, int start)
	{
		private const int Page = 0x4000;
		private readonly byte[] _buf = new byte[Page + 2];
		private int _filePos = start;
		private int _vpos;

		public uint Read(int nb)
		{
			if ( _vpos == 0 )
			{
				Refill();
			}

			_vpos = ( _vpos - nb ) & 0x1ffff;
			var index = ( _vpos >> 3 ) ^ 0x3ff0;
			return ( uint ) ( ( ( _buf[index] | ( _buf[index + 1] << 8 ) ) >> ( _vpos & 7 ) ) &
							~( ~0u << nb ) );
		}

		/// <summary>Both parts of the page come from consecutive stream bytes, shifted by the rotation</summary>
		private void Refill()
		{
			Copy(LegacyRotation, Page - LegacyRotation);
			Copy(0, LegacyRotation);
		}

		private void Copy(int to, int count)
		{
			var available = Math.Max(0, Math.Min(count, data.Length - _filePos));
			if ( available > 0 )
			{
				// Array.Copy throws for a source index past the end even when it copies nothing
				Array.Copy(data, _filePos, _buf, to, available);
			}

			_filePos += count;
		}
	}

	/// <summary>
	///     16 byte blocks of 11 (14 bit) or 14 (12 bit) pixels per row. Every third value is a
	///     2 bit scale that applies to the following deltas, the rest are predicted from the
	///     previous pixel of the same parity.
	/// </summary>
	private static ushort[] DecodeBlocks(byte[] data, int offset, uint size, int width, int height,
		int bits)
	{
		var twelve = bits == 12;
		var perBlock = twelve ? 14 : 11;
		if ( width % perBlock != 0 )
		{
			throw new InvalidDataException("RW2 row is not a whole number of blocks");
		}

		var rowBytes = width / perBlock * 16L;
		if ( rowBytes * height > size )
		{
			throw new InvalidDataException("RW2 data is shorter than the image needs");
		}

		var mosaic = new ushort[width * height];
		Parallel.For(0, height, row =>
		{
			var position = offset + ( row * rowBytes );
			var column = row * width;
			Span<uint> page = stackalloc uint[18];
			for ( var block = 0; block < width / perBlock; block++, position += 16 )
			{
				if ( twelve )
				{
					ReadPage12(data, ( int ) position, page);
				}
				else
				{
					ReadPage14(data, ( int ) position, page);
				}

				column = DecodeBlock(page, mosaic, column, perBlock, twelve);
			}
		});
		return mosaic;
	}

	private static int DecodeBlock(ReadOnlySpan<uint> page, ushort[] output, int column,
		int perBlock, bool twelve)
	{
		var baseStart = twelve ? 0x80u : 0x200u;
		var baseLimit = twelve ? 0x800u : 0x2000u;
		Span<uint> oddEven = stackalloc uint[2];
		Span<uint> nonZero = stackalloc uint[2];
		uint pixelBase = 0, multiplier = 0;
		var next = 0;
		for ( var pix = 0; pix < perBlock; pix++ )
		{
			if ( pix % 3 == 2 )
			{
				var scale = page[next++];
				if ( scale == 3 )
				{
					scale = 4;
				}

				pixelBase = baseStart << ( int ) scale;
				multiplier = 1u << ( int ) scale;
			}

			var parity = pix % 2;
			var value = oddEven[parity] != 0
				? Accumulate(page[next++], multiplier, pixelBase < baseLimit, pixelBase,
					ref nonZero[parity])
				: FirstOfParity(page[next++], ref oddEven[parity], ref nonZero[parity]);
			output[column++] = ToSample(value);
		}

		return column;
	}

	/// <summary>Later values of a parity are deltas on top of the last non-zero one</summary>
	private static uint Accumulate(uint value, uint multiplier, bool basePlausible, uint pixelBase,
		ref uint nonZero)
	{
		value *= multiplier;
		if ( basePlausible && nonZero > pixelBase )
		{
			value += nonZero - pixelBase;
		}

		nonZero = value;
		return value;
	}

	/// <summary>A zero first value repeats the last non-zero one</summary>
	private static uint FirstOfParity(uint value, ref uint oddEven, ref uint nonZero)
	{
		oddEven = value;
		if ( value != 0 )
		{
			nonZero = value;
			return value;
		}

		return nonZero;
	}

	/// <summary>
	///     Values below the offset clamp to 0. A value cannot get above the range: a delta is at
	///     most 8 bits (12 bit data) or 10 bits (14 bit) times 16 and only a few of them add up.
	/// </summary>
	private static ushort ToSample(uint value) => ( ushort ) ( value < 0xf ? 0 : value - 0xf );

	/// <summary>The block is read back to front: byte 15 holds the first bits</summary>
	private static void ReadPage14(byte[] d, int p, Span<uint> o)
	{
		uint W(int i) => d[p + 15 - i];
		o[0] = ( W(0) << 6 ) | ( W(1) >> 2 );
		o[1] = ( ( ( W(1) & 0x3 ) << 12 ) | ( W(2) << 4 ) | ( W(3) >> 4 ) ) & 0x3fff;
		o[2] = ( W(3) >> 2 ) & 0x3;
		o[3] = ( ( W(3) & 0x3 ) << 8 ) | W(4);
		o[4] = ( W(5) << 2 ) | ( W(6) >> 6 );
		o[5] = ( ( W(6) & 0x3f ) << 4 ) | ( W(7) >> 4 );
		o[6] = ( W(7) >> 2 ) & 0x3;
		o[7] = ( ( W(7) & 0x3 ) << 8 ) | W(8);
		o[8] = ( ( W(9) << 2 ) & 0x3fc ) | ( W(10) >> 6 );
		o[9] = ( ( W(10) << 4 ) | ( W(11) >> 4 ) ) & 0x3ff;
		o[10] = ( W(11) >> 2 ) & 0x3;
		o[11] = ( ( W(11) & 0x3 ) << 8 ) | W(12);
		o[12] = ( ( ( W(13) << 2 ) & 0x3fc ) | ( W(14) >> 6 ) ) & 0x3ff;
		o[13] = ( ( W(14) << 4 ) | ( W(15) >> 4 ) ) & 0x3ff;
	}

	private static void ReadPage12(byte[] d, int p, Span<uint> o)
	{
		uint W(int i) => d[p + 15 - i];
		o[0] = ( W(0) << 4 ) | ( W(1) >> 4 );
		o[1] = ( ( ( W(1) & 0xf ) << 8 ) | W(2) ) & 0xfff;
		o[2] = ( W(3) >> 6 ) & 0x3;
		o[3] = ( ( W(3) & 0x3f ) << 2 ) | ( W(4) >> 6 );
		o[4] = ( ( W(4) & 0x3f ) << 2 ) | ( W(5) >> 6 );
		o[5] = ( ( W(5) & 0x3f ) << 2 ) | ( W(6) >> 6 );
		o[6] = ( W(6) >> 4 ) & 0x3;
		o[7] = ( ( W(6) & 0xf ) << 4 ) | ( W(7) >> 4 );
		o[8] = ( ( W(7) & 0xf ) << 4 ) | ( W(8) >> 4 );
		o[9] = ( ( W(8) & 0xf ) << 4 ) | ( W(9) >> 4 );
		o[10] = ( W(9) >> 2 ) & 0x3;
		o[11] = ( ( W(9) & 0x3 ) << 6 ) | ( W(10) >> 2 );
		o[12] = ( ( W(10) & 0x3 ) << 6 ) | ( W(11) >> 2 );
		o[13] = ( ( W(11) & 0x3 ) << 6 ) | ( W(12) >> 2 );
		o[14] = W(12) & 0x3;
		o[15] = W(13);
		o[16] = W(14);
		o[17] = W(15);
	}
}
