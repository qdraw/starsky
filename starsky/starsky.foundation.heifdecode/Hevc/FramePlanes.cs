namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Decoded sample planes of a picture, before cropping (4:2:0, 4:2:2 or 4:0:0)</summary>
internal sealed class FramePlanes
{
	public FramePlanes(Sps sps)
	{
		BitDepthLuma = sps.BitDepthLuma;
		BitDepthChroma = sps.BitDepthChroma;
		var count = sps.ChromaArrayType == 0 ? 1 : 3;
		Planes = new ushort[count][];
		Widths = new int[count];
		Heights = new int[count];
		for ( var c = 0; c < count; c++ )
		{
			Widths[c] = c == 0 ? sps.Width : sps.Width / sps.SubWidthC;
			Heights[c] = c == 0 ? sps.Height : sps.Height / sps.SubHeightC;
			Planes[c] = new ushort[Widths[c] * Heights[c]];
		}
	}

	public int BitDepthLuma { get; }
	public int BitDepthChroma { get; }

	/// <summary>Y, Cb, Cr; only Y for 4:0:0. Row-major, stride = width.</summary>
	public ushort[][] Planes { get; }

	public int[] Widths { get; }
	public int[] Heights { get; }
}
