using System;
using System.IO;
using System.Linq;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>
///     Baseline (sequential, Huffman, 8 bit) JPEG with one scan, as used by the tiles of lossy
///     DNG. Chroma planes are repeated rather than interpolated when they are subsampled.
/// </summary>
internal static class BaselineJpegDecoder
{
	private static readonly byte[] ZigZag =
	[
		0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27,
		20, 13, 6, 7, 14, 21, 28, 35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
		58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63
	];

	/// <summary>Row i holds the weights of the cosine basis function i over eight samples</summary>
	private static readonly float[] Cosines = BuildCosines();

	private static float[] BuildCosines()
	{
		var table = new float[64];
		for ( var u = 0; u < 8; u++ )
		{
			var scale = u == 0 ? Math.Sqrt(0.125) : 0.5;
			for ( var x = 0; x < 8; x++ )
			{
				table[( u * 8 ) + x] =
					( float ) ( scale * Math.Cos(( ( 2 * x ) + 1 ) * u * Math.PI / 16) );
			}
		}

		return table;
	}

	/// <param name="Pixels">Interleaved, RGB for three components</param>
	public sealed record Result(int Width, int Height, int Components, byte[] Pixels);

	private sealed class Component
	{
		public int Id;
		public int H = 1;
		public int V = 1;
		public int Quant;
		public int DcTable;
		public int AcTable;
		public int Predictor;
		public byte[] Plane = [];
		public int Stride;
	}

	private sealed class Huffman
	{
		private readonly int[] _maxCode = new int[18];
		private readonly int[] _valuePointer = new int[17];
		private readonly int[] _minCode = new int[17];
		private readonly byte[] _values;

		public Huffman(ReadOnlySpan<byte> counts, byte[] values)
		{
			_values = values;
			var code = 0;
			var index = 0;
			for ( var length = 1; length <= 16; length++ )
			{
				_valuePointer[length] = index;
				_minCode[length] = code;
				code += counts[length - 1];
				index += counts[length - 1];
				_maxCode[length] = counts[length - 1] == 0 ? -1 : code - 1;
				code <<= 1;
			}

			_maxCode[17] = int.MaxValue;
		}

		public int Read(BitReader reader)
		{
			var code = 0;
			for ( var length = 1; length <= 16; length++ )
			{
				code = ( code << 1 ) | reader.Bit();
				// canonical codes: a code that is not above the largest of this length is one of them
				if ( _maxCode[length] >= 0 && code <= _maxCode[length] )
				{
					return _values[_valuePointer[length] + code - _minCode[length]];
				}
			}

			throw new InvalidDataException("Bad Huffman code in JPEG");
		}
	}

	private sealed class BitReader(byte[] data, int position, int end)
	{
		private int _bits;
		private int _count;

		public int Bit()
		{
			if ( _count == 0 )
			{
				if ( position >= end )
				{
					throw new InvalidDataException("JPEG data ended early");
				}

				var b = data[position++];
				if ( b == 0xff )
				{
					var next = position < end ? data[position] : 0;
					if ( next == 0 )
					{
						position++;
					}
					else
					{
						// a marker inside the entropy coded data
						throw new InvalidDataException("Unexpected marker in JPEG data");
					}
				}

				_bits = b;
				_count = 8;
			}

			_count--;
			return ( _bits >> _count ) & 1;
		}

		public int Bits(int n)
		{
			var value = 0;
			for ( var i = 0; i < n; i++ )
			{
				value = ( value << 1 ) | Bit();
			}

			return value;
		}

		/// <summary>Skips to the byte after the next RSTn marker</summary>
		public void Restart()
		{
			_count = 0;
			while ( position + 1 < end &&
					!( data[position] == 0xff && data[position + 1] is >= 0xd0 and <= 0xd7 ) )
			{
				position++;
			}

			position += 2;
		}
	}

	private sealed class Frame
	{
		public int Width;
		public int Height;
		public Component[] Components = [];
		public readonly ushort[][] Quant = new ushort[4][];
		public readonly Huffman?[] Dc = new Huffman?[4];
		public readonly Huffman?[] Ac = new Huffman?[4];
		public int RestartInterval;
		public int AdobeTransform = -1;
	}

	private static void EnsureJpegStart(byte[] data, int offset, int length)
	{
		if ( offset < 0 || offset + length > data.Length || length < 4 || data[offset] != 0xff ||
			 data[offset + 1] != 0xd8 )
		{
			throw new InvalidDataException("Not a JPEG");
		}
	}

	public static Result Decode(byte[] data, int offset, int length)
	{
		var end = offset + length;
		EnsureJpegStart(data, offset, length);
		var frame = new Frame();
		var pos = offset + 2;
		while ( pos + 4 <= end )
		{
			if ( data[pos] != 0xff )
			{
				pos++;
				continue;
			}

			var marker = data[pos + 1];
			if ( marker is 0xff or 0x00 or 0x01 or >= 0xd0 and <= 0xd7 )
			{
				// fill bytes advance by one, stand-alone markers by their two bytes
				pos += marker == 0xff ? 1 : 2;
				continue;
			}

			if ( marker == 0xd9 )
			{
				break;
			}

			var body = pos + 4;
			var bodyEnd = SegmentEnd(data, pos, end);

			if ( marker == 0xda )
			{
				return DecodeScan(data, body, bodyEnd, end, frame);
			}

			ReadSegment(data, marker, body, bodyEnd, frame);
			pos = bodyEnd;
		}

		throw new InvalidDataException("JPEG without image data");
	}

	private static int SegmentEnd(byte[] data, int pos, int end)
	{
		var segmentLength = ( data[pos + 2] << 8 ) | data[pos + 3];
		var bodyEnd = pos + 2 + segmentLength;
		return segmentLength < 2 || bodyEnd > end
			? throw new InvalidDataException("JPEG segment outside the data")
			: bodyEnd;
	}

	private static void ReadSegment(byte[] data, int marker, int body, int bodyEnd, Frame frame)
	{
		switch ( marker )
		{
			case 0xc0:
			case 0xc1:
				ReadFrame(data, body, bodyEnd, frame);
				break;
			case 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce
				or 0xcf:
				throw new NotSupportedException("Only baseline JPEG is supported");
			case 0xc4:
				ReadHuffmanTables(data, body, bodyEnd, frame);
				break;
			case 0xdb:
				ReadQuantTables(data, body, bodyEnd, frame);
				break;
			case 0xdd:
				frame.RestartInterval = ( data[body] << 8 ) | data[body + 1];
				break;
			case 0xee when bodyEnd - body >= 12 && data[body] == 'A' && data[body + 1] == 'd':
				frame.AdobeTransform = data[body + 11];
				break;
		}
	}

	private static void ReadFrame(byte[] data, int body, int bodyEnd, Frame frame)
	{
		if ( bodyEnd - body < 6 || data[body] != 8 )
		{
			throw new NotSupportedException("Only 8 bit JPEG is supported");
		}

		frame.Height = ( data[body + 1] << 8 ) | data[body + 2];
		frame.Width = ( data[body + 3] << 8 ) | data[body + 4];
		var count = data[body + 5];
		if ( frame.Width == 0 || frame.Height == 0 || count is not ( 1 or 3 ) ||
			 bodyEnd - body < 6 + ( count * 3 ) )
		{
			throw new InvalidDataException("Unsupported JPEG frame");
		}

		RawLimits.CheckImage(frame.Width, frame.Height, count, data.Length);

		frame.Components = new Component[count];
		for ( var i = 0; i < count; i++ )
		{
			var p = body + 6 + ( i * 3 );
			var c = new Component
			{
				Id = data[p],
				H = count == 1 ? 1 : data[p + 1] >> 4,
				V = count == 1 ? 1 : data[p + 1] & 15,
				Quant = data[p + 2] & 3
			};
			if ( c.H is < 1 or > 4 || c.V is < 1 or > 4 )
			{
				throw new InvalidDataException("Unsupported JPEG sampling");
			}

			frame.Components[i] = c;
		}
	}

	private static void ReadHuffmanTables(byte[] data, int body, int bodyEnd, Frame frame)
	{
		var p = body;
		while ( p + 17 <= bodyEnd )
		{
			var info = data[p];
			var counts = new byte[16];
			Array.Copy(data, p + 1, counts, 0, 16);
			var total = 0;
			foreach ( var c in counts )
			{
				total += c;
			}

			if ( p + 17 + total > bodyEnd || ( info & 15 ) > 3 )
			{
				throw new InvalidDataException("Bad JPEG Huffman table");
			}

			var values = new byte[total];
			Array.Copy(data, p + 17, values, 0, total);
			var table = new Huffman(counts, values);
			if ( info >> 4 == 0 )
			{
				frame.Dc[info & 15] = table;
			}
			else
			{
				frame.Ac[info & 15] = table;
			}

			p += 17 + total;
		}
	}

	private static void ReadQuantTables(byte[] data, int body, int bodyEnd, Frame frame)
	{
		var p = body;
		while ( p < bodyEnd )
		{
			var wide = data[p] >> 4 != 0;
			var id = data[p] & 15;
			var size = wide ? 128 : 64;
			if ( id > 3 || p + 1 + size > bodyEnd )
			{
				throw new InvalidDataException("Bad JPEG quantisation table");
			}

			var table = new ushort[64];
			for ( var i = 0; i < 64; i++ )
			{
				table[ZigZag[i]] = wide
					? ( ushort ) ( ( data[p + 1 + ( i * 2 )] << 8 ) | data[p + 2 + ( i * 2 )] )
					: data[p + 1 + i];
			}

			frame.Quant[id] = table;
			p += 1 + size;
		}
	}

	private static Result DecodeScan(byte[] data, int body, int bodyEnd, int end, Frame frame)
	{
		var comps = frame.Components;
		BindScanComponents(data, body, comps);
		var (hMax, vMax) = MaxSampling(comps);
		var mcusX = ( frame.Width + ( 8 * hMax ) - 1 ) / ( 8 * hMax );
		var mcusY = ( frame.Height + ( 8 * vMax ) - 1 ) / ( 8 * vMax );
		foreach ( var c in comps )
		{
			c.Stride = mcusX * c.H * 8;
			c.Plane = new byte[c.Stride * mcusY * c.V * 8];
		}

		var reader = new BitReader(data, bodyEnd, end);
		var coefficients = new int[64];
		var block = new float[64];
		for ( var mcu = 0; mcu < mcusX * mcusY; mcu++ )
		{
			if ( frame.RestartInterval > 0 && mcu > 0 && mcu % frame.RestartInterval == 0 )
			{
				reader.Restart();
				foreach ( var c in comps )
				{
					c.Predictor = 0;
				}
			}

			DecodeMcu(reader, frame, mcu % mcusX, mcu / mcusX, coefficients, block);
		}

		return Assemble(frame, hMax, vMax);
	}

	private static void BindScanComponents(byte[] data, int body, Component[] comps)
	{
		if ( comps.Length == 0 || data[body] != comps.Length )
		{
			throw new NotSupportedException("Only single scan JPEG is supported");
		}

		for ( var i = 0; i < comps.Length; i++ )
		{
			var p = body + 1 + ( i * 2 );
			var c = Array.Find(comps, x => x.Id == data[p]) ??
					throw new InvalidDataException("JPEG scan names an unknown component");
			c.DcTable = data[p + 1] >> 4 & 3;
			c.AcTable = data[p + 1] & 3;
		}
	}

	private static (int H, int V) MaxSampling(Component[] comps) =>
		(comps.Max(c => c.H), comps.Max(c => c.V));

	private static void DecodeMcu(BitReader reader, Frame frame, int mx, int my,
		int[] coefficients, float[] block)
	{
		foreach ( var c in frame.Components )
		{
			for ( var v = 0; v < c.V; v++ )
			{
				for ( var h = 0; h < c.H; h++ )
				{
					DecodeBlock(reader, frame, c, coefficients);
					Idct(coefficients, block, c,
						( ( ( my * c.V ) + v ) * 8 * c.Stride ) + ( ( ( mx * c.H ) + h ) * 8 ));
				}
			}
		}
	}

	private static void DecodeBlock(BitReader reader, Frame frame, Component c, int[] output)
	{
		var dc = frame.Dc[c.DcTable] ?? throw new InvalidDataException("Missing JPEG DC table");
		var ac = frame.Ac[c.AcTable] ?? throw new InvalidDataException("Missing JPEG AC table");
		var quant = frame.Quant[c.Quant] ?? throw new InvalidDataException("Missing JPEG quant table");
		Array.Clear(output);
		var size = dc.Read(reader);
		c.Predictor += Extend(reader.Bits(size), size);
		output[0] = c.Predictor * quant[0];
		for ( var k = 1; k < 64; )
		{
			var symbol = ac.Read(reader);
			var run = symbol >> 4;
			var bits = symbol & 15;
			if ( bits == 0 )
			{
				if ( run != 15 )
				{
					break;
				}

				k += 16;
				continue;
			}

			k += run;
			if ( k > 63 )
			{
				throw new InvalidDataException("JPEG block overflows");
			}

			var natural = ZigZag[k];
			output[natural] = Extend(reader.Bits(bits), bits) * quant[natural];
			k++;
		}
	}

	private static int Extend(int value, int bits)
	{
		if ( bits == 0 )
		{
			return 0;
		}

		return value < 1 << ( bits - 1 ) ? value - ( 1 << bits ) + 1 : value;
	}

	private static void Idct(int[] coefficients, float[] temp, Component c, int destination)
	{
		// columns first, then rows
		for ( var x = 0; x < 8; x++ )
		{
			for ( var y = 0; y < 8; y++ )
			{
				float sum = 0;
				for ( var v = 0; v < 8; v++ )
				{
					sum += Cosines[( v * 8 ) + y] * coefficients[( v * 8 ) + x];
				}

				temp[( y * 8 ) + x] = sum;
			}
		}

		for ( var y = 0; y < 8; y++ )
		{
			for ( var x = 0; x < 8; x++ )
			{
				float sum = 0;
				for ( var u = 0; u < 8; u++ )
				{
					sum += Cosines[( u * 8 ) + x] * temp[( y * 8 ) + u];
				}

				c.Plane[destination + ( y * c.Stride ) + x] =
					( byte ) Math.Clamp(( int ) Math.Round(sum + 128), 0, 255);
			}
		}
	}

	private static Result Assemble(Frame frame, int hMax, int vMax)
	{
		var comps = frame.Components;
		var width = frame.Width;
		var height = frame.Height;
		var pixels = new byte[width * height * comps.Length];
		var rgb = comps.Length == 3 && IsYCbCr(frame);
		for ( var y = 0; y < height; y++ )
		{
			RawDeadline.Check();
			for ( var x = 0; x < width; x++ )
			{
				var o = ( ( y * width ) + x ) * comps.Length;
				for ( var i = 0; i < comps.Length; i++ )
				{
					var c = comps[i];
					pixels[o + i] = c.Plane[( ( y * c.V / vMax ) * c.Stride ) + ( x * c.H / hMax )];
				}

				if ( rgb )
				{
					ToRgb(pixels, o);
				}
			}
		}

		return new Result(width, height, comps.Length, pixels);
	}

	/// <summary>Like libjpeg: the Adobe marker decides, else component ids R, G, B mean plain RGB</summary>
	private static bool IsYCbCr(Frame frame)
	{
		if ( frame.AdobeTransform >= 0 )
		{
			return frame.AdobeTransform != 0;
		}

		var c = frame.Components;
		return !( c[0].Id == 'R' && c[1].Id == 'G' && c[2].Id == 'B' );
	}

	private static void ToRgb(byte[] pixels, int o)
	{
		double y = pixels[o], cb = pixels[o + 1] - 128.0, cr = pixels[o + 2] - 128.0;
		pixels[o] = ( byte ) Math.Clamp(( int ) Math.Round(y + ( 1.402 * cr )), 0, 255);
		pixels[o + 1] = ( byte ) Math.Clamp(
			( int ) Math.Round(y - ( 0.344136 * cb ) - ( 0.714136 * cr )), 0, 255);
		pixels[o + 2] = ( byte ) Math.Clamp(( int ) Math.Round(y + ( 1.772 * cb )), 0, 255);
	}
}
