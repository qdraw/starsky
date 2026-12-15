using System.Collections.Generic;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>Sample adaptive offset parameters of one CTB (7.3.8.3), per colour component</summary>
internal sealed class SaoParams
{
	public const int None = 0;
	public const int Band = 1;
	public const int Edge = 2;

	public int[] TypeIdx { get; } = new int[3];

	/// <summary>Final signed offsets, already shifted by log2_sao_offset_scale; edge offsets carry their implied signs</summary>
	public int[][] OffsetVal { get; } = [new int[4], new int[4], new int[4]];

	public int[] BandPosition { get; } = new int[3];
	public int[] EoClass { get; } = new int[3];

	public SaoParams Clone()
	{
		var copy = new SaoParams();
		for ( var c = 0; c < 3; c++ )
		{
			copy.TypeIdx[c] = TypeIdx[c];
			copy.BandPosition[c] = BandPosition[c];
			copy.EoClass[c] = EoClass[c];
			OffsetVal[c].CopyTo(copy.OffsetVal[c], 0);
		}

		return copy;
	}
}

/// <summary>Coefficients of one transform block, row major (<c>Coefficients[y * size + x]</c>)</summary>
internal sealed class ResidualBlock
{
	public required int CIdx { get; init; }
	public required int Log2Size { get; init; }
	public required int[] Coefficients { get; init; }
	public bool TransformSkip { get; init; }
	public int ScanIdx { get; init; }
}

/// <summary>A leaf of the transform tree. Prediction is needed for every one, residuals only when coded.</summary>
internal sealed class TuSyntax
{
	/// <summary>Luma position and size of the luma transform block</summary>
	public required int X { get; init; }

	public required int Y { get; init; }
	public required int Log2Size { get; init; }
	public required int TrafoDepth { get; init; }
	public required int BlkIdx { get; init; }
	public bool CbfLuma { get; init; }
	public bool CbfCb { get; init; }
	public bool CbfCr { get; init; }

	/// <summary>4:2:2 only: the flags of the lower of the two chroma blocks</summary>
	public bool CbfCb2 { get; init; }

	public bool CbfCr2 { get; init; }

	/// <summary>
	///     Whether the chroma blocks are predicted and reconstructed with this unit. False for the
	///     first three 4x4 luma blocks of an 8x8 split: their chroma comes with the fourth.
	/// </summary>
	public bool HasChroma { get; init; }

	/// <summary>Luma position and log2 size (of the chroma block) that <see cref="Cb" /> and <see cref="Cr" /> belong to</summary>
	public int ChromaX { get; init; }

	public int ChromaY { get; init; }
	public int ChromaLog2Size { get; init; }

	public ResidualBlock? Luma { get; set; }
	public ResidualBlock? Cb { get; set; }
	public ResidualBlock? Cr { get; set; }

	/// <summary>4:2:2 only: the lower chroma block, below <see cref="Cb" /> and <see cref="Cr" /></summary>
	public ResidualBlock? Cb2 { get; set; }

	public ResidualBlock? Cr2 { get; set; }
}

internal sealed class CuSyntax
{
	public required int X { get; init; }
	public required int Y { get; init; }
	public required int Log2Size { get; init; }
	public bool TransquantBypass { get; set; }

	/// <summary>PART_NxN: four luma prediction blocks of half the size</summary>
	public bool PartNxN { get; set; }

	/// <summary>Luma intra prediction mode per prediction block (one, or four for NxN)</summary>
	public int[] IntraLumaModes { get; set; } = [];

	/// <summary>The chroma mode IntraPredModeC (8.4.3), or -1 without chroma</summary>
	public int IntraChromaMode { get; set; } = -1;

	/// <summary>CuQpDeltaVal when the CU ended: it carries over within a quantization group</summary>
	public int CuQpDeltaVal { get; set; }

	/// <summary>Top left corner of the quantization group of this CU</summary>
	public int QuantGroupX { get; set; }

	public int QuantGroupY { get; set; }

	/// <summary>CuQpOffsetCb and CuQpOffsetCr in effect at the end of the CU</summary>
	public int CuQpOffsetCb { get; set; }

	public int CuQpOffsetCr { get; set; }

	public List<TuSyntax> Tus { get; } = [];
}

/// <summary>Everything the parser read from one CTU</summary>
internal sealed class CtuSyntax
{
	public required int CtbAddrRs { get; init; }

	/// <summary>Luma position of the CTB</summary>
	public required int X { get; init; }

	public required int Y { get; init; }
	public required int SliceAddrRs { get; init; }
	public required SliceHeader Slice { get; init; }
	public SaoParams? Sao { get; set; }
	public List<CuSyntax> Cus { get; } = [];
}
