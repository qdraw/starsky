using System;
using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.rawdecode.Codecs;

/// <summary>
///     Sony ARW1 (A100, A200, A230, A290, A300, A330, A350, A380, A390): one fixed Huffman code
///     over the differences between neighbouring photosites. The sensor is stored column by
///     column, from the right edge to the left, with the even rows first and the odd rows after.
/// </summary>
internal static class SonyArw1Decoder
{
	private const int PeekBits = 15;

	/// <summary>
	///     Code length in bits (high byte) and the number of bits that follow it (low byte), for
	///     the 18 codes of the table. They fill the 15 bit lookup space in order, so a code of
	///     <c>n</c> bits owns <c>32768 &gt;&gt; n</c> slots.
	/// </summary>
	private static readonly ushort[] Codes =
	[
		0xf11, 0xf10, 0xe0f, 0xd0e, 0xc0d, 0xb0c, 0xa0b, 0x90a, 0x809, 0x708, 0x607, 0x506,
		0x405, 0x304, 0x303, 0x300, 0x202, 0x201
	];

	private static readonly ushort[] Lookup = BuildLookup();

	private static ushort[] BuildLookup()
	{
		var table = new ushort[1 << PeekBits];
		var next = 0;
		foreach ( var code in Codes )
		{
			var slots = 32768 >> ( code >> 8 );
			Array.Fill(table, code, next, slots);
			next += slots;
		}

		return table;
	}

	/// <param name="data">The file</param>
	/// <param name="offset">Start of the compressed data</param>
	/// <param name="rawWidth">Columns stored</param>
	/// <param name="rawHeight">Rows stored; some are padding</param>
	/// <param name="height">Rows that are kept</param>
	public static ushort[] Decode(byte[] data, int offset, int rawWidth, int rawHeight, int height)
	{
		if ( offset <= 0 || offset >= data.Length || rawWidth <= 0 || rawHeight < 2 ||
			 height <= 0 || height > rawHeight || ( long ) rawWidth * rawHeight > RawLimits.MaxPixels )
		{
			throw new InvalidDataException("Implausible ARW1 layout");
		}

		RawLimits.CheckImage(rawWidth, rawHeight, 1, data.Length);

		var mosaic = new ushort[rawWidth * height];
		var reader = new BitReader(data, offset);
		var sum = 0;
		var rowOrder = ColumnRowOrder(rawHeight);
		for ( var col = rawWidth - 1; col >= 0; col-- )
		{
			foreach ( var row in rowOrder )
			{
				sum += reader.ReadDifference();
				if ( row < height )
				{
					mosaic[( row * rawWidth ) + col] = ( ushort ) sum;
				}
			}

			if ( reader.Overrun )
			{
				throw new InvalidDataException("ARW1 data ended early");
			}
		}

		return mosaic;
	}

	/// <summary>
	///     The rows of a column in the order they are stored: the even ones, then the odd ones.
	///     With an odd number of rows the odd ones are never reached, like in dcraw.
	/// </summary>
	private static int[] ColumnRowOrder(int rawHeight)
	{
		var order = new List<int>();
		for ( var row = 0; row < rawHeight; row += 2 )
		{
			RawDeadline.Check();
			order.Add(row);
		}

		for ( var row = 1; rawHeight % 2 == 0 && row < rawHeight; row += 2 )
		{
			order.Add(row);
		}

		return order.ToArray();
	}

	private sealed class BitReader(byte[] data, int position)
	{
		private uint _buffer;
		private int _bits;

		/// <summary>True once more than a few bytes past the end have been asked for</summary>
		public bool Overrun => position > data.Length + 8;

		private void Fill()
		{
			while ( _bits <= 24 )
			{
				var value = position < data.Length ? data[position] : 0u;
				position++;
				_buffer = ( _buffer << 8 ) | value;
				_bits += 8;
			}
		}

		private uint Take(int count)
		{
			Fill();
			_bits -= count;
			return ( _buffer >> _bits ) & ( ( 1u << count ) - 1 );
		}

		public int ReadDifference()
		{
			Fill();
			var entry = Lookup[( _buffer >> ( _bits - PeekBits ) ) & ( ( 1 << PeekBits ) - 1 )];
			_bits -= entry >> 8;
			var length = entry & 0xff;
			if ( length == 16 )
			{
				return -32768;
			}

			if ( length == 0 )
			{
				return 0;
			}

			var diff = ( int ) Take(length);
			return ( diff & ( 1 << ( length - 1 ) ) ) == 0 ? diff - ( ( 1 << length ) - 1 ) : diff;
		}
	}
}
