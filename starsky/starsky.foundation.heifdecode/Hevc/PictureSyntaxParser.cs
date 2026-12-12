using System;
using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Parses the slice data of all slice segments of a picture into CTU syntax</summary>
internal static class PictureSyntaxParser
{
	/// <exception cref="InvalidDataException">Corrupt slice data, or CTBs left uncovered</exception>
	/// <exception cref="NotSupportedException">PCM or range extension tools that change the syntax</exception>
	public static void Parse(HevcPicture picture, Action<CtuSyntax> sink)
	{
		var state = new PictureSyntaxState(picture.Sps, picture.Pps);
		foreach ( var segment in picture.Slices )
		{
			new SliceDataParser(state, segment, sink).Parse();
		}

		if ( state.ParsedCtbs != picture.Sps.PicSizeInCtbs )
		{
			throw new InvalidDataException(
				$"Slices cover {state.ParsedCtbs} of {picture.Sps.PicSizeInCtbs} CTBs");
		}
	}
}
