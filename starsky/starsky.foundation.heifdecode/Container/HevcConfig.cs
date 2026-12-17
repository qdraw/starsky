using System.Collections.Generic;
using System.IO;

namespace starsky.foundation.heifdecode.Container;

/// <summary>One NAL unit without its length prefix; the 2 byte header is still in <see cref="Data" /></summary>
internal sealed record HevcNalUnit(int Type, byte[] Data);

/// <summary>HEVCDecoderConfigurationRecord of an hvcC box (ISO 14496-15)</summary>
internal sealed record HevcConfig(
	int ProfileIdc,
	int LevelIdc,
	int ChromaFormat,
	int BitDepthLuma,
	int BitDepthChroma,
	int NalLengthSize,
	IReadOnlyList<HevcNalUnit> ParameterSets)
{
	public const int NalVps = 32;
	public const int NalSps = 33;
	public const int NalPps = 34;

	public static HevcConfig Parse(ByteReader reader)
	{
		reader.U8(); // configurationVersion
		var profile = reader.U8();
		reader.Skip(4 + 6); // compatibility flags, constraint indicator flags
		var level = reader.U8();
		reader.Skip(2 + 1); // min_spatial_segmentation_idc, parallelismType
		var chroma = reader.U8() & 3;
		var bitDepthLuma = ( reader.U8() & 7 ) + 8;
		var bitDepthChroma = ( reader.U8() & 7 ) + 8;
		reader.Skip(2); // avgFrameRate
		var lengthSize = ( reader.U8() & 3 ) + 1;
		var arrays = reader.U8();

		var nalUnits = new List<HevcNalUnit>();
		for ( var a = 0; a < arrays; a++ )
		{
			var type = reader.U8() & 0x3F;
			int count = reader.U16();
			for ( var n = 0; n < count; n++ )
			{
				int length = reader.U16();
				nalUnits.Add(new HevcNalUnit(type, reader.Bytes(length)));
			}
		}

		return new HevcConfig(profile & 0x1F, level, chroma, bitDepthLuma, bitDepthChroma,
			lengthSize, nalUnits);
	}

	/// <summary>Splits an item's data (length prefixed NAL units) as stored in a HEIF file</summary>
	public List<HevcNalUnit> SplitNalUnits(byte[] data)
	{
		var result = new List<HevcNalUnit>();
		var reader = new ByteReader(data);
		while ( reader.Remaining > 0 )
		{
			var length = reader.UnsignedOfSize(NalLengthSize);
			if ( length < 2 || length > ( ulong ) reader.Remaining )
			{
				throw new InvalidDataException("Invalid NAL unit length");
			}

			var nal = reader.Bytes(( int ) length);
			result.Add(new HevcNalUnit(( nal[0] >> 1 ) & 0x3F, nal));
		}

		return result;
	}
}
