using System;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     Turns the parsed syntax of an intra picture into samples: intra prediction, scaling,
///     inverse transform and the residual addition (H.265 8.4 and 8.6). Loop filters are separate.
///     CTUs must be fed in decoding order.
/// </summary>
internal sealed class HevcReconstructor
{
	private static readonly int[] LevelScale = [40, 45, 51, 57, 64, 72];
	private static readonly int[] ChromaQpTable = [29, 30, 31, 32, 33, 33, 34, 34, 35, 35, 36, 36, 37, 37];

	private readonly Sps _sps;
	private readonly Pps _pps;
	private readonly TileLayout _layout;
	private readonly int _width4;
	private readonly int[] _decodedSlice; // sliceAddrRs + 1 per 4x4 luma block, 0 = not decoded yet
	private readonly int[][][] _scalingFactors = new int[4][][];
	private readonly ScalingListData? _scalingList;
	private readonly int[] _refs = new int[129];
	private readonly int[] _residual = new int[32 * 32];
	private readonly int[] _scaled = new int[32 * 32];
	private readonly int[] _scratch = new int[32 * 32];

	private int _lastQpY;
	private int _qgX = -1;
	private int _qgY = -1;
	private int _qgPred;
	private int _sliceAddrRs;

	public HevcReconstructor(HevcPicture picture)
	{
		_sps = picture.Sps;
		_pps = picture.Pps;
		if ( _sps.ImplicitRdpcmEnabled || _sps.ExplicitRdpcmEnabled || _sps.TransformSkipRotationEnabled ||
		     _pps.CrossComponentPredictionEnabled )
		{
			throw new NotSupportedException("RDPCM, transform skip rotation or cross-component prediction");
		}

		_layout = new TileLayout(_sps, _pps);
		Frame = new FramePlanes(_sps);
		_width4 = _sps.Width >> 2;
		_decodedSlice = new int[_width4 * ( _sps.Height >> 2 )];
		MinCbWidth = _sps.Width >> _sps.Log2MinCbSize;
		QpY = new sbyte[MinCbWidth * ( _sps.Height >> _sps.Log2MinCbSize )];
		Bypass = new bool[QpY.Length];
		EdgeVertical = new bool[_decodedSlice.Length];
		EdgeHorizontal = new bool[_decodedSlice.Length];
		CtbSlice = new SliceHeader?[_sps.PicSizeInCtbs];
		CtbSliceAddr = new int[_sps.PicSizeInCtbs];
		CtbSao = new SaoParams?[_sps.PicSizeInCtbs];
		if ( _sps.ScalingListEnabled )
		{
			_scalingList = _pps.ScalingList ?? _sps.ScalingList ?? ScalingListData.CreateDefault();
		}
	}

	public FramePlanes Frame { get; }

	/// <summary>Left edge of a 4x4 luma block is a transform or coding block edge</summary>
	public bool[] EdgeVertical { get; }

	/// <summary>Top edge of a 4x4 luma block is a transform or coding block edge</summary>
	public bool[] EdgeHorizontal { get; }

	/// <summary>cu_transquant_bypass_flag per minimum coding block: such samples skip the loop filters</summary>
	public bool[] Bypass { get; }

	public SliceHeader?[] CtbSlice { get; }
	public int[] CtbSliceAddr { get; }
	public SaoParams?[] CtbSao { get; }
	public int Width4 => _width4;

	/// <summary>QpY of every minimum coding block, for the deblocking filter</summary>
	public sbyte[] QpY { get; }

	public int MinCbWidth { get; }

	public void Consume(CtuSyntax ctu)
	{
		var sliceQp = ctu.Slice.SliceQpY(_pps);
		_sliceAddrRs = ctu.SliceAddrRs;
		_currentCtb = ctu.CtbAddrRs;
		CtbSlice[ctu.CtbAddrRs] = ctu.Slice;
		CtbSliceAddr[ctu.CtbAddrRs] = ctu.SliceAddrRs;
		CtbSao[ctu.CtbAddrRs] = ctu.Sao;
		var ctbX = ctu.CtbAddrRs % _sps.PicWidthInCtbs;
		var ts = _layout.RsToTs[ctu.CtbAddrRs];
		var firstInTile = ts == 0 || _layout.TileIdTs[ts] != _layout.TileIdTs[ts - 1];
		var wppRowStart = _pps.EntropyCodingSyncEnabled && ctbX == _layout.TileStartX(ctbX);
		if ( ctu.CtbAddrRs == ctu.SliceAddrRs || firstInTile || wppRowStart )
		{
			_lastQpY = sliceQp;
		}

		foreach ( var cu in ctu.Cus )
		{
			ReconstructCu(ctu, cu, sliceQp);
		}
	}

	private void ReconstructCu(CtuSyntax ctu, CuSyntax cu, int sliceQp)
	{
		var qpY = DeriveQpY(cu, sliceQp);
		var minCb = _sps.Log2MinCbSize;
		var units = ( 1 << cu.Log2Size ) >> minCb;
		for ( var j = 0; j < units; j++ )
		{
			var offset = ( ( ( cu.Y >> minCb ) + j ) * MinCbWidth ) + ( cu.X >> minCb );
			Array.Fill(QpY, ( sbyte ) qpY, offset, units);
			Array.Fill(Bypass, cu.TransquantBypass, offset, units);
		}

		_lastQpY = qpY;
		foreach ( var tu in cu.Tus )
		{
			ReconstructTu(ctu, cu, tu, qpY);
		}
	}

	/// <summary>8.6.1: predicted QP of the quantization group plus the coded delta</summary>
	private int DeriveQpY(CuSyntax cu, int sliceQp)
	{
		if ( !_pps.CuQpDeltaEnabled )
		{
			return sliceQp;
		}

		if ( cu.QuantGroupX != _qgX || cu.QuantGroupY != _qgY )
		{
			_qgX = cu.QuantGroupX;
			_qgY = cu.QuantGroupY;
			var previous = _lastQpY;
			var mask = ( 1 << _sps.Log2CtbSize ) - 1;
			var qpA = ( _qgX & mask ) != 0 ? QpAt(_qgX - 1, _qgY) : previous;
			var qpB = ( _qgY & mask ) != 0 ? QpAt(_qgX, _qgY - 1) : previous;
			_qgPred = ( qpA + qpB + 1 ) >> 1;
		}

		var offset = _sps.QpBdOffsetY;
		return ( ( _qgPred + cu.CuQpDeltaVal + 52 + ( 2 * offset ) ) % ( 52 + offset ) ) - offset;
	}

	private int QpAt(int x, int y)
	{
		return QpY[( ( y >> _sps.Log2MinCbSize ) * MinCbWidth ) + ( x >> _sps.Log2MinCbSize )];
	}

	private void ReconstructTu(CtuSyntax ctu, CuSyntax cu, TuSyntax tu, int qpY)
	{
		var log2 = tu.Log2Size;
		var lumaMode = cu.IntraLumaModes[PartitionOf(cu, tu)];

		ReconstructBlock(cu, new BlockInfo(0, tu.X, tu.Y, log2, lumaMode, qpY + _sps.QpBdOffsetY), tu.Luma);

		// mark before chroma: the chroma neighbours lie outside this TU anyway
		var size4 = Math.Max(1, ( 1 << log2 ) >> 2);
		for ( var k = 0; k < size4; k++ )
		{
			EdgeVertical[( ( ( tu.Y >> 2 ) + k ) * _width4 ) + ( tu.X >> 2 )] = true;
			EdgeHorizontal[( ( tu.Y >> 2 ) * _width4 ) + ( tu.X >> 2 ) + k] = true;
		}

		for ( var j = 0; j < size4; j++ )
		{
			Array.Fill(_decodedSlice, _sliceAddrRs + 1, ( ( ( tu.Y >> 2 ) + j ) * _width4 ) + ( tu.X >> 2 ), size4);
		}

		if ( !tu.HasChroma )
		{
			return;
		}

		var xc = tu.ChromaX / _sps.SubWidthC;
		var yc = tu.ChromaY / _sps.SubHeightC;
		var cbQp = ChromaQp(qpY, _pps.CbQpOffset + ctu.Slice.SliceCbQpOffset + cu.CuQpOffsetCb);
		var crQp = ChromaQp(qpY, _pps.CrQpOffset + ctu.Slice.SliceCrQpOffset + cu.CuQpOffsetCr);
		ReconstructChroma(cu, tu, 1, new ChromaPlace(xc, yc, cbQp), tu.Cb, tu.Cb2);
		ReconstructChroma(cu, tu, 2, new ChromaPlace(xc, yc, crQp), tu.Cr, tu.Cr2);
	}

	private readonly record struct ChromaPlace(int X, int Y, int Qp);

	/// <summary>
	///     One chroma component of a unit. 4:2:2 has two square blocks on top of each other; the
	///     lower one is predicted from the reconstructed upper one, so they go one after the other.
	/// </summary>
	private void ReconstructChroma(CuSyntax cu, TuSyntax tu, int cIdx, ChromaPlace place, ResidualBlock? upper,
		ResidualBlock? lower)
	{
		var log2 = tu.ChromaLog2Size;
		ReconstructBlock(cu, new BlockInfo(cIdx, place.X, place.Y, log2, cu.IntraChromaMode, place.Qp), upper);
		if ( _sps.ChromaArrayType == 2 )
		{
			ReconstructBlock(cu,
				new BlockInfo(cIdx, place.X, place.Y + ( 1 << log2 ), log2, cu.IntraChromaMode, place.Qp), lower);
		}
	}

	/// <summary>Where a block is, how big, how it is predicted and quantised</summary>
	private readonly record struct BlockInfo(int CIdx, int X, int Y, int Log2, int Mode, int Qp);

	/// <summary>Index of the NxN prediction block that holds the transform block (0 for 2Nx2N)</summary>
	private static int PartitionOf(CuSyntax cu, TuSyntax tu)
	{
		if ( !cu.PartNxN )
		{
			return 0;
		}

		var half = 1 << ( cu.Log2Size - 1 );
		var row = tu.Y - cu.Y >= half ? 2 : 0;
		var column = tu.X - cu.X >= half ? 1 : 0;
		return row + column;
	}

	/// <summary>Qp' of a chroma component (8.6.1)</summary>
	private int ChromaQp(int qpY, int offset)
	{
		var qpi = Math.Clamp(qpY + offset, -_sps.QpBdOffsetC, 57);
		var qpc = _sps.ChromaArrayType == 1 ? MapChromaQp(qpi) : Math.Min(qpi, 51);
		return qpc + _sps.QpBdOffsetC;
	}

	/// <summary>Table 8-10 for 4:2:0</summary>
	internal static int MapChromaQp(int qpi)
	{
		if ( qpi < 30 )
		{
			return qpi;
		}

		return qpi >= 43 ? qpi - 6 : ChromaQpTable[qpi - 30];
	}

	private void ReconstructBlock(CuSyntax cu, BlockInfo block, ResidualBlock? residual)
	{
		var (cIdx, x0, y0, log2, mode, qp) = block;
		var plane = Frame.Planes[cIdx];
		var stride = Frame.Widths[cIdx];
		var bitDepth = cIdx == 0 ? _sps.BitDepthLuma : _sps.BitDepthChroma;
		GatherReferences(cIdx, x0, y0, 1 << log2, bitDepth);
		if ( !_sps.IntraSmoothingDisabled && cIdx == 0 )
		{
			IntraPredictor.Filter(_refs, log2, mode, cIdx, bitDepth, _sps.StrongIntraSmoothingEnabled);
		}

		IntraPredictor.Predict(_refs, log2, mode, cIdx, bitDepth, new IntraPredictor.Target(plane, stride, x0, y0));
		if ( residual == null )
		{
			return;
		}

		var size = 1 << log2;
		if ( cu.TransquantBypass )
		{
			Array.Copy(residual.Coefficients, _residual, size * size);
		}
		else
		{
			Scale(residual, qp, bitDepth);
			InverseTransform.Apply(_scaled, log2, cIdx == 0 && log2 == 2, residual.TransformSkip, bitDepth,
				_residual, _scratch);
		}

		var max = ( 1 << bitDepth ) - 1;
		for ( var y = 0; y < size; y++ )
		{
			var row = ( ( y0 + y ) * stride ) + x0;
			for ( var x = 0; x < size; x++ )
			{
				plane[row + x] = ( ushort ) Math.Clamp(plane[row + x] + _residual[( y * size ) + x], 0, max);
			}
		}
	}

	/// <summary>8.6.4.1 scaling of the transform coefficient levels</summary>
	private void Scale(ResidualBlock block, int qp, int bitDepth)
	{
		var log2 = block.Log2Size;
		var size = 1 << log2;
		var bdShift = bitDepth + log2 - 5;
		var rounding = 1L << ( bdShift - 1 );
		var scale = ( long ) LevelScale[qp % 6] << ( qp / 6 );
		var useList = _scalingList != null && !( block.TransformSkip && size > 4 );
		var factors = useList ? ScalingFactors(log2 - 2, block.CIdx) : null;
		var levels = block.Coefficients;
		for ( var i = 0; i < size * size; i++ )
		{
			var level = levels[i];
			if ( level == 0 )
			{
				_scaled[i] = 0;
				continue;
			}

			var m = factors == null ? 16 : factors[i];
			_scaled[i] = ( int ) Math.Clamp(( ( level * m * scale ) + rounding ) >> bdShift, -32768, 32767);
		}
	}

	private int[] ScalingFactors(int sizeId, int cIdx)
	{
		var matrixId = sizeId == 3 ? 0 : cIdx; // intra only
		_scalingFactors[sizeId] ??= new int[6][];
		var cached = _scalingFactors[sizeId][matrixId];
		if ( cached != null )
		{
			return cached;
		}

		var list = _scalingList!.Lists[sizeId][matrixId];
		var size = 4 << sizeId;
		var factors = new int[size * size];
		if ( sizeId == 0 )
		{
			FillScalingFactors(factors, list, 2, 1, 4);
		}
		else
		{
			FillScalingFactors(factors, list, 3, size / 8, size);
			if ( sizeId > 1 )
			{
				factors[0] = _scalingList.Dc[sizeId - 2][matrixId];
			}
		}

		_scalingFactors[sizeId][matrixId] = factors;
		return factors;
	}

	/// <summary>Spreads a list in diagonal scan order over the matrix; larger matrices repeat each entry ratio x ratio times</summary>
	private static void FillScalingFactors(int[] factors, byte[] list, int log2ListSize, int ratio, int size)
	{
		for ( var i = 0; i < list.Length; i++ )
		{
			var (x, y) = ScanOrder.At(log2ListSize, 0, i);
			for ( var j = 0; j < ratio; j++ )
			{
				for ( var k = 0; k < ratio; k++ )
				{
					factors[( ( ( y * ratio ) + j ) * size ) + ( x * ratio ) + k] = list[i];
				}
			}
		}
	}

	/// <summary>8.4.4.2.2: availability marking and substitution of the neighbouring samples</summary>
	private void GatherReferences(int cIdx, int x0, int y0, int n, int bitDepth)
	{
		var plane = Frame.Planes[cIdx];
		var stride = Frame.Widths[cIdx];
		var sx = cIdx == 0 ? 1 : _sps.SubWidthC;
		var sy = cIdx == 0 ? 1 : _sps.SubHeightC;
		var total = 4 * n + 1;
		var available = new bool[total];
		var any = false;

		// the corner and the left column (bottom to top), then the top row
		for ( var i = 0; i < total; i++ )
		{
			var (px, py) = ReferencePosition(i, n, x0, y0);
			if ( IsAvailable(px * sx, py * sy) )
			{
				available[i] = true;
				any = true;
				_refs[i] = plane[( py * stride ) + px];
			}
		}

		if ( !any )
		{
			Array.Fill(_refs, 1 << ( bitDepth - 1 ), 0, total);
			return;
		}

		if ( !available[0] )
		{
			var first = 1;
			while ( !available[first] )
			{
				first++;
			}

			_refs[0] = _refs[first];
		}

		for ( var i = 1; i < total; i++ )
		{
			if ( !available[i] )
			{
				_refs[i] = _refs[i - 1];
			}
		}
	}

	/// <summary>Position of entry i of the reference array: left column bottom up, the corner, then the top row</summary>
	private static (int X, int Y) ReferencePosition(int i, int n, int x0, int y0)
	{
		var n2 = 2 * n;
		if ( i < n2 )
		{
			return (x0 - 1, y0 + ( n2 - 1 - i ));
		}

		return i == n2 ? (x0 - 1, y0 - 1) : (x0 + ( i - n2 - 1 ), y0 - 1);
	}

	/// <summary>A luma position is usable when already reconstructed in the same slice and tile</summary>
	private bool IsAvailable(int lumaX, int lumaY)
	{
		if ( lumaX < 0 || lumaY < 0 || lumaX >= _sps.Width || lumaY >= _sps.Height )
		{
			return false;
		}

		if ( _decodedSlice[( ( lumaY >> 2 ) * _width4 ) + ( lumaX >> 2 )] != _sliceAddrRs + 1 )
		{
			return false;
		}

		if ( !_pps.TilesEnabled )
		{
			return true;
		}

		var log2 = _sps.Log2CtbSize;
		var rs = ( ( lumaY >> log2 ) * _sps.PicWidthInCtbs ) + ( lumaX >> log2 );
		return _layout.TileIdRs(rs) == _layout.TileIdRs(_currentCtb);
	}

	private int _currentCtb;
}
