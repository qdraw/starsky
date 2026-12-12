using System;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Parse and reconstruct one coded picture</summary>
internal static class HevcFrameDecoder
{
	/// <summary>Fully reconstructed samples: prediction, residual, deblocking and SAO</summary>
	public static FramePlanes Decode(HevcPicture picture)
	{
		var reconstructor = new HevcReconstructor(picture);
		PictureSyntaxParser.Parse(picture, reconstructor.Consume);
		LoopFilter.Apply(picture.Sps, picture.Pps, reconstructor);
		return reconstructor.Frame;
	}

	/// <summary>Samples before the in-loop filters were applied</summary>
	public static FramePlanes DecodeUnfiltered(HevcPicture picture)
	{
		var reconstructor = new HevcReconstructor(picture);
		PictureSyntaxParser.Parse(picture, reconstructor.Consume);
		return reconstructor.Frame;
	}
}
