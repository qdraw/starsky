using System.IO;

namespace starsky.foundation.heifdecode.Container;

/// <summary>
///     One ISO base media box: <see cref="ContentStart" /> is after the size, type and any
///     extended type, <see cref="End" /> is the first byte after the box.
/// </summary>
internal readonly record struct BoxHeader(string Type, int ContentStart, int End);

internal static class BoxReader
{
	/// <summary>
	///     Reads the next box header. False when fewer than a header's worth of bytes is left
	///     (trailing padding); throws when the box claims more bytes than its parent has.
	/// </summary>
	public static bool TryRead(ByteReader reader, out BoxHeader box)
	{
		box = default;
		if ( reader.Remaining < 8 )
		{
			return false;
		}

		var start = reader.Position;
		var size = reader.U32();
		var type = reader.FourCc();
		ulong total = size;
		switch ( size )
		{
			case 1:
				total = reader.U64();
				break;
			case 0:
				// Runs to the end of the parent (only allowed for the last box)
				total = ( ulong ) ( reader.End - start );
				break;
		}

		if ( type == "uuid" )
		{
			reader.Skip(16);
		}

		var headerLength = ( ulong ) ( reader.Position - start );
		if ( total < headerLength || total > ( ulong ) ( reader.End - start ) )
		{
			throw new InvalidDataException($"Invalid size of box '{type}'");
		}

		box = new BoxHeader(type, reader.Position, start + ( int ) total);
		return true;
	}
}
