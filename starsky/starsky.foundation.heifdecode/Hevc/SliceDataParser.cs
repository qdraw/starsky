using System;
using System.IO;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>What the parsers of all slice segments of one picture share</summary>
internal sealed class PictureSyntaxState
{
	public PictureSyntaxState(Sps sps, Pps pps)
	{
		Sps = sps;
		Pps = pps;
		Layout = new TileLayout(sps, pps);
		SliceAddrRsOfCtb = new int[sps.PicSizeInCtbs];
		Array.Fill(SliceAddrRsOfCtb, -1);
		SaoOfCtb = new SaoParams?[sps.PicSizeInCtbs];
		MinCbWidth = sps.Width >> sps.Log2MinCbSize;
		CtDepth = new byte[MinCbWidth * ( sps.Height >> sps.Log2MinCbSize )];
		Width4 = sps.Width >> 2;
		IntraModeY = new byte[Width4 * ( sps.Height >> 2 )];
	}

	public Sps Sps { get; }
	public Pps Pps { get; }
	public TileLayout Layout { get; }

	/// <summary>SliceAddrRs of the slice each CTB belongs to, -1 for CTBs not parsed yet</summary>
	public int[] SliceAddrRsOfCtb { get; }

	public SaoParams?[] SaoOfCtb { get; }
	public int MinCbWidth { get; }

	/// <summary>Coding quadtree depth per minimum coding block</summary>
	public byte[] CtDepth { get; }

	public int Width4 { get; }

	/// <summary>IntraPredModeY per 4x4 luma block</summary>
	public byte[] IntraModeY { get; }

	/// <summary>Context variables stored after the second CTB of a row (wavefront synchronisation)</summary>
	public byte[]? WppContexts { get; set; }

	/// <summary>Context variables at the end of the previous slice segment (dependent slice segments)</summary>
	public byte[]? SegmentEndContexts { get; set; }

	public int CurrentSliceAddrRs { get; set; }
	public int ParsedCtbs { get; set; }
}

/// <summary>
///     slice_segment_data() of H.265 7.3.8 for intra slices: the CTU loop with wavefront and tile
///     substreams, SAO parameters, the coding quadtree, intra mode derivation, the transform tree
///     and residual coding. It only parses; sample reconstruction consumes the <see cref="CtuSyntax" /> it emits.
/// </summary>
internal sealed class SliceDataParser
{
	// 9.3.4.2.5: sig_coeff_flag context of the positions of a 4x4 block
	private static readonly byte[] CtxIdxMap4X4 = [0, 1, 4, 5, 2, 3, 4, 5, 6, 6, 8, 8, 7, 7, 8, 8];

	private static readonly int[] ChromaModeCandidates = [0, 26, 10, 1];

	private readonly Sps _sps;
	private readonly Pps _pps;
	private readonly PictureSyntaxState _pic;
	private readonly SliceSegment _segment;
	private readonly SliceHeader _header;
	private readonly Action<CtuSyntax> _sink;
	private readonly CabacEngine _cabac;
	private readonly int _log2MinCuQpDeltaSize;
	private readonly int _log2MinCuChromaQpOffsetSize;
	private readonly bool _hasChroma;
	private byte[] _contexts;
	private int _sliceAddrRs;
	private int _currentTileId;

	private bool _isCuQpDeltaCoded;
	private int _cuQpDeltaVal;
	private int _quantGroupX;
	private int _quantGroupY;
	private bool _isCuChromaQpOffsetCoded;
	private int _cuQpOffsetCb;
	private int _cuQpOffsetCr;

	public SliceDataParser(PictureSyntaxState picture, SliceSegment segment, Action<CtuSyntax> sink)
	{
		_pic = picture;
		_sps = picture.Sps;
		_pps = picture.Pps;
		_segment = segment;
		_header = segment.Header;
		_sink = sink;
		_log2MinCuQpDeltaSize = _sps.Log2CtbSize - _pps.DiffCuQpDeltaDepth;
		_log2MinCuChromaQpOffsetSize = _sps.Log2CtbSize - _pps.DiffCuChromaQpOffsetDepth;
		_hasChroma = _sps.ChromaArrayType != 0;
		_cabac = new CabacEngine(segment.Rbsp.Data, _header.DataOffset);
		_contexts = CabacContexts.Initialize(_header.SliceQpY(_pps));

		if ( _sps.TransformSkipContextEnabled || _sps.PersistentRiceAdaptationEnabled )
		{
			throw new NotSupportedException("transform_skip_context / persistent_rice_adaptation");
		}
	}

	/// <exception cref="InvalidDataException">Corrupt slice data</exception>
	/// <exception cref="NotSupportedException">PCM, or range extension tools that change the syntax</exception>
	public void Parse()
	{
		var layout = _pic.Layout;
		_sliceAddrRs = _header.DependentSliceSegment ? _pic.CurrentSliceAddrRs : _header.SegmentAddress;
		_pic.CurrentSliceAddrRs = _sliceAddrRs;

		var startTs = layout.RsToTs[_header.SegmentAddress];
		var ts = startTs;
		var substream = 0;
		var firstEscaped = _segment.Rbsp.UnescapedToEscaped(_header.DataOffset);
		long entryPointSum = 0;

		while ( true )
		{
			HeifDeadline.Check();
			var rs = layout.TsToRs[ts];
			if ( _pic.SliceAddrRsOfCtb[rs] != -1 )
			{
				throw new InvalidDataException("A CTB is coded twice");
			}

			_currentTileId = layout.TileIdTs[ts];
			PrepareContexts(ts, rs, ts == startTs);
			ParseCtu(rs);
			_pic.ParsedCtbs++;

			StoreWppContexts(rs);
			var endOfSliceSegment = _cabac.DecodeTerminate() == 1;
			ts++;
			if ( endOfSliceSegment )
			{
				CheckTerminated(true);
				break;
			}

			if ( ts >= _sps.PicSizeInCtbs )
			{
				throw new InvalidDataException("Slice segment runs past the end of the picture");
			}

			if ( StartsNewSubstream(ts) )
			{
				var nextByte = FinishSubstream();
				CheckEntryPoint(substream, nextByte, firstEscaped, ref entryPointSum);
				substream++;
				_cabac.Initialize(nextByte);
			}
		}

		if ( _pps.DependentSliceSegmentsEnabled )
		{
			_pic.SegmentEndContexts = ( byte[] ) _contexts.Clone();
		}
	}

	private bool StartsNewSubstream(int ts)
	{
		var layout = _pic.Layout;
		var nextRs = layout.TsToRs[ts];
		var newTile = _pps.TilesEnabled && layout.TileIdTs[ts] != layout.TileIdTs[ts - 1];
		var newRow = _pps.EntropyCodingSyncEnabled && ( nextRs % _sps.PicWidthInCtbs == 0 ||
		                                                 layout.TileIdTs[ts] != layout.TileIdRs(nextRs - 1) );
		return newTile || newRow;
	}

	/// <returns>The byte where the next substream starts</returns>
	private int FinishSubstream()
	{
		if ( _cabac.DecodeTerminate() != 1 )
		{
			throw new InvalidDataException("end_of_subset_one_bit is not 1");
		}

		CheckTerminated(false);
		return ( int ) ( ( _cabac.BitPosition + 7 ) / 8 );
	}

	private void CheckEntryPoint(int substream, int nextByte, long firstEscaped, ref long entryPointSum)
	{
		if ( substream >= _header.EntryPointOffsets.Count )
		{
			return;
		}

		entryPointSum += _header.EntryPointOffsets[substream];
		var expected = _segment.Rbsp.EscapedToUnescaped(( int ) ( firstEscaped + entryPointSum ));
		if ( expected != nextByte )
		{
			throw new InvalidDataException(
				$"Substream {substream + 1} starts at byte {nextByte}, the entry point says {expected}");
		}
	}

	/// <summary>
	///     After a terminating bin of 1 the arithmetic decoder has read the stop bit as the last
	///     bit of its offset register; zeros pad up to the byte boundary (and, at the very end,
	///     cabac_zero_words may follow).
	/// </summary>
	private void CheckTerminated(bool endOfSegment)
	{
		var data = _segment.Rbsp.Data;
		var position = _cabac.BitPosition;
		if ( !BitAt(data, position - 1) )
		{
			throw new InvalidDataException("The arithmetic code does not end with the stop bit");
		}

		for ( var bit = position; bit % 8 != 0; bit++ )
		{
			if ( BitAt(data, bit) )
			{
				throw new InvalidDataException("Non-zero padding after the arithmetic code");
			}
		}

		if ( !endOfSegment )
		{
			return;
		}

		for ( var i = ( int ) ( ( position + 7 ) / 8 ); i < data.Length; i++ )
		{
			if ( data[i] != 0 )
			{
				throw new InvalidDataException("Data after the end of the slice segment");
			}
		}
	}

	private static bool BitAt(byte[] data, long bit)
	{
		return ( ( data[bit >> 3] >> ( 7 - ( int ) ( bit & 7 ) ) ) & 1 ) == 1;
	}

	// ---- context variable initialisation, storage and synchronisation (9.3.1, 9.3.2) ----

	private void PrepareContexts(int ts, int rs, bool firstInSegment)
	{
		var layout = _pic.Layout;
		var firstInTile = ts == 0 || layout.TileIdTs[ts] != layout.TileIdTs[ts - 1];
		var ctbX = rs % _sps.PicWidthInCtbs;
		var firstInRowOfTile = _pps.EntropyCodingSyncEnabled && ctbX == layout.TileStartX(ctbX);

		if ( firstInTile )
		{
			_contexts = CabacContexts.Initialize(_header.SliceQpY(_pps));
			return;
		}

		if ( !firstInSegment && !firstInRowOfTile )
		{
			return;
		}

		if ( firstInSegment && _header.DependentSliceSegment && _pic.SegmentEndContexts != null )
		{
			_contexts = ( byte[] ) _pic.SegmentEndContexts.Clone();
		}
		else
		{
			_contexts = CabacContexts.Initialize(_header.SliceQpY(_pps));
		}

		if ( firstInRowOfTile && TopRightAvailable(rs) && _pic.WppContexts != null )
		{
			_contexts = ( byte[] ) _pic.WppContexts.Clone();
		}
	}

	/// <summary>The CTB above and to the right is in the same slice and tile (6.4.1)</summary>
	private bool TopRightAvailable(int rs)
	{
		var width = _sps.PicWidthInCtbs;
		var x = rs % width;
		var y = rs / width;
		if ( y == 0 || x + 1 >= width )
		{
			return false;
		}

		var topRight = rs - width + 1;
		return _pic.SliceAddrRsOfCtb[topRight] == _sliceAddrRs &&
		       _pic.Layout.TileIdRs(topRight) == _currentTileId;
	}

	private void StoreWppContexts(int rs)
	{
		if ( !_pps.EntropyCodingSyncEnabled )
		{
			return;
		}

		var ctbX = rs % _sps.PicWidthInCtbs;
		if ( ctbX == _pic.Layout.TileStartX(ctbX) + 1 )
		{
			_pic.WppContexts = ( byte[] ) _contexts.Clone();
		}
	}

	private int Bin(int ctxIdx) => _cabac.DecodeBin(_contexts, ctxIdx);

	// ---- availability ----

	/// <summary>6.4.1 for the left and above neighbours: inside the picture, same slice and tile</summary>
	private bool Available(int xCur, int yCur, int xNb, int yNb)
	{
		if ( xNb < 0 || yNb < 0 || xNb >= _sps.Width || yNb >= _sps.Height )
		{
			return false;
		}

		var log2 = _sps.Log2CtbSize;
		if ( ( xNb >> log2 ) == ( xCur >> log2 ) && ( yNb >> log2 ) == ( yCur >> log2 ) )
		{
			return true;
		}

		var rs = ( ( yNb >> log2 ) * _sps.PicWidthInCtbs ) + ( xNb >> log2 );
		return _pic.SliceAddrRsOfCtb[rs] == _sliceAddrRs && _pic.Layout.TileIdRs(rs) == _currentTileId;
	}

	// ---- CTU, SAO ----

	private void ParseCtu(int rs)
	{
		var ctbX = rs % _sps.PicWidthInCtbs;
		var ctbY = rs / _sps.PicWidthInCtbs;
		_pic.SliceAddrRsOfCtb[rs] = _sliceAddrRs;
		var ctu = new CtuSyntax
		{
			CtbAddrRs = rs,
			X = ctbX << _sps.Log2CtbSize,
			Y = ctbY << _sps.Log2CtbSize,
			SliceAddrRs = _sliceAddrRs,
			Slice = _header
		};

		if ( _header.SaoLuma || _header.SaoChroma )
		{
			ctu.Sao = ParseSao(rs, ctbX, ctbY);
			_pic.SaoOfCtb[rs] = ctu.Sao;
		}

		CodingQuadtree(ctu, ctu.X, ctu.Y, _sps.Log2CtbSize, 0);
		_sink(ctu);
	}

	private SaoParams ParseSao(int rs, int rx, int ry)
	{
		var merge = ParseSaoMergeCandidate(rs, rx, ry);
		if ( merge >= 0 )
		{
			return _pic.SaoOfCtb[merge]?.Clone() ?? new SaoParams();
		}

		var sao = new SaoParams();
		for ( var cIdx = 0; cIdx < ( _hasChroma ? 3 : 1 ); cIdx++ )
		{
			if ( cIdx == 0 ? _header.SaoLuma : _header.SaoChroma )
			{
				ParseSaoComponent(sao, cIdx);
			}
		}

		return sao;
	}

	/// <returns>The CTB to copy the parameters from, or -1 without a merge</returns>
	private int ParseSaoMergeCandidate(int rs, int rx, int ry)
	{
		var layout = _pic.Layout;
		var width = _sps.PicWidthInCtbs;
		if ( rx > 0 && rs > _sliceAddrRs && layout.TileIdRs(rs) == layout.TileIdRs(rs - 1) &&
		     Bin(CabacContexts.SaoMergeFlag) == 1 )
		{
			return rs - 1;
		}

		if ( ry > 0 && rs - width >= _sliceAddrRs && layout.TileIdRs(rs) == layout.TileIdRs(rs - width) &&
		     Bin(CabacContexts.SaoMergeFlag) == 1 )
		{
			return rs - width;
		}

		return -1;
	}

	private void ParseSaoComponent(SaoParams sao, int cIdx)
	{
		if ( cIdx == 2 )
		{
			sao.TypeIdx[2] = sao.TypeIdx[1];
			sao.EoClass[2] = sao.EoClass[1];
		}
		else
		{
			sao.TypeIdx[cIdx] = ParseSaoTypeIdx();
		}

		if ( sao.TypeIdx[cIdx] == SaoParams.None )
		{
			return;
		}

		var offsets = ReadSaoOffsetMagnitudes(cIdx);
		if ( sao.TypeIdx[cIdx] == SaoParams.Band )
		{
			for ( var i = 0; i < 4; i++ )
			{
				if ( offsets[i] != 0 && _cabac.DecodeBypass() == 1 )
				{
					offsets[i] = -offsets[i];
				}
			}

			sao.BandPosition[cIdx] = ( int ) _cabac.DecodeBypassBits(5);
		}
		else
		{
			offsets[2] = -offsets[2];
			offsets[3] = -offsets[3];
			if ( cIdx != 2 )
			{
				sao.EoClass[cIdx] = ( int ) _cabac.DecodeBypassBits(2);
			}
		}

		var scale = cIdx == 0 ? _pps.Log2SaoOffsetScaleLuma : _pps.Log2SaoOffsetScaleChroma;
		for ( var i = 0; i < 4; i++ )
		{
			sao.OffsetVal[cIdx][i] = offsets[i] << scale;
		}
	}

	/// <summary>sao_offset_abs: truncated unary with bypass bins</summary>
	private int[] ReadSaoOffsetMagnitudes(int cIdx)
	{
		var bitDepth = cIdx == 0 ? _sps.BitDepthLuma : _sps.BitDepthChroma;
		var cMax = ( 1 << ( Math.Min(bitDepth, 10) - 5 ) ) - 1;
		var offsets = new int[4];
		for ( var i = 0; i < 4; i++ )
		{
			var value = 0;
			while ( value < cMax && _cabac.DecodeBypass() == 1 )
			{
				value++;
			}

			offsets[i] = value;
		}

		return offsets;
	}

	private int ParseSaoTypeIdx()
	{
		if ( Bin(CabacContexts.SaoTypeIdx) == 0 )
		{
			return SaoParams.None;
		}

		return _cabac.DecodeBypass() == 0 ? SaoParams.Band : SaoParams.Edge;
	}

	// ---- coding quadtree and coding unit ----

	private void CodingQuadtree(CtuSyntax ctu, int x0, int y0, int log2Cb, int depth)
	{
		var size = 1 << log2Cb;
		bool split;
		if ( x0 + size <= _sps.Width && y0 + size <= _sps.Height && log2Cb > _sps.Log2MinCbSize )
		{
			split = DecodeSplitCuFlag(x0, y0, depth);
		}
		else
		{
			split = log2Cb > _sps.Log2MinCbSize;
		}

		if ( _pps.CuQpDeltaEnabled && log2Cb >= _log2MinCuQpDeltaSize )
		{
			_isCuQpDeltaCoded = false;
			_cuQpDeltaVal = 0;
			_quantGroupX = x0;
			_quantGroupY = y0;
		}

		if ( _header.CuChromaQpOffsetEnabled && log2Cb >= _log2MinCuChromaQpOffsetSize )
		{
			_isCuChromaQpOffsetCoded = false;
		}

		if ( !split )
		{
			CodingUnit(ctu, x0, y0, log2Cb, depth);
			return;
		}

		var half = size >> 1;
		var x1 = x0 + half;
		var y1 = y0 + half;
		CodingQuadtree(ctu, x0, y0, log2Cb - 1, depth + 1);
		if ( x1 < _sps.Width )
		{
			CodingQuadtree(ctu, x1, y0, log2Cb - 1, depth + 1);
		}

		if ( y1 < _sps.Height )
		{
			CodingQuadtree(ctu, x0, y1, log2Cb - 1, depth + 1);
		}

		if ( x1 < _sps.Width && y1 < _sps.Height )
		{
			CodingQuadtree(ctu, x1, y1, log2Cb - 1, depth + 1);
		}
	}

	private bool DecodeSplitCuFlag(int x0, int y0, int depth)
	{
		var ctxInc = 0;
		if ( Available(x0, y0, x0 - 1, y0) && DepthAt(x0 - 1, y0) > depth )
		{
			ctxInc++;
		}

		if ( Available(x0, y0, x0, y0 - 1) && DepthAt(x0, y0 - 1) > depth )
		{
			ctxInc++;
		}

		return Bin(CabacContexts.SplitCuFlag + ctxInc) == 1;
	}

	private int DepthAt(int x, int y)
	{
		return _pic.CtDepth[( ( y >> _sps.Log2MinCbSize ) * _pic.MinCbWidth ) + ( x >> _sps.Log2MinCbSize )];
	}

	private void CodingUnit(CtuSyntax ctu, int x0, int y0, int log2Cb, int depth)
	{
		var cu = new CuSyntax { X = x0, Y = y0, Log2Size = log2Cb };
		ctu.Cus.Add(cu);
		var size = 1 << log2Cb;

		if ( _pps.TransquantBypassEnabled )
		{
			cu.TransquantBypass = Bin(CabacContexts.CuTransquantBypassFlag) == 1;
		}

		// I slices only: every CU is intra
		if ( log2Cb == _sps.Log2MinCbSize )
		{
			cu.PartNxN = Bin(CabacContexts.PartMode) == 0;
		}

		var minCb = _sps.Log2MinCbSize;
		var cbUnits = size >> minCb;
		for ( var j = 0; j < cbUnits; j++ )
		{
			for ( var i = 0; i < cbUnits; i++ )
			{
				_pic.CtDepth[( ( ( y0 >> minCb ) + j ) * _pic.MinCbWidth ) + ( x0 >> minCb ) + i] = ( byte ) depth;
			}
		}

		if ( !cu.PartNxN && _sps.PcmEnabled && log2Cb >= _sps.Log2MinPcmCbSize &&
		     log2Cb <= _sps.Log2MaxPcmCbSize && _cabac.DecodeTerminate() == 1 )
		{
			throw new NotSupportedException("PCM coding units");
		}

		ParseIntraModes(cu, x0, y0, size);

		var maxTrafoDepth = _sps.MaxTransformHierarchyDepthIntra + ( cu.PartNxN ? 1 : 0 );
		TransformTree(cu, new TuNode(x0, y0, x0, y0, log2Cb, 0, 0), maxTrafoDepth, default);

		cu.CuQpDeltaVal = _cuQpDeltaVal;
		cu.QuantGroupX = _quantGroupX;
		cu.QuantGroupY = _quantGroupY;
		cu.CuQpOffsetCb = _cuQpOffsetCb;
		cu.CuQpOffsetCr = _cuQpOffsetCr;
	}

	private void ParseIntraModes(CuSyntax cu, int x0, int y0, int size)
	{
		var parts = cu.PartNxN ? 4 : 1;
		var pbSize = cu.PartNxN ? size >> 1 : size;
		var prev = new bool[parts];
		for ( var p = 0; p < parts; p++ )
		{
			prev[p] = Bin(CabacContexts.PrevIntraLumaPredFlag) == 1;
		}

		cu.IntraLumaModes = new int[parts];
		for ( var p = 0; p < parts; p++ )
		{
			var xPb = x0 + ( ( p & 1 ) * pbSize );
			var yPb = y0 + ( ( p >> 1 ) * pbSize );
			var (mpmIdx, rem) = ParseLumaModeSyntax(prev[p]);
			var mode = DeriveLumaMode(xPb, yPb, prev[p], mpmIdx, rem);
			cu.IntraLumaModes[p] = mode;
			StoreIntraMode(xPb, yPb, pbSize, mode);
		}

		if ( _hasChroma )
		{
			var chromaSyntax = ParseIntraChromaPredMode();
			cu.IntraChromaMode = DeriveChromaMode(chromaSyntax, cu.IntraLumaModes[0], _sps.ChromaArrayType);
		}
	}

	private (int MpmIdx, int RemMode) ParseLumaModeSyntax(bool prevFlag)
	{
		if ( !prevFlag )
		{
			return (0, ( int ) _cabac.DecodeBypassBits(5));
		}

		if ( _cabac.DecodeBypass() == 0 )
		{
			return (0, 0);
		}

		return (_cabac.DecodeBypass() == 1 ? 2 : 1, 0);
	}

	private void StoreIntraMode(int xPb, int yPb, int pbSize, int mode)
	{
		var units = pbSize >> 2;
		for ( var j = 0; j < units; j++ )
		{
			for ( var i = 0; i < units; i++ )
			{
				_pic.IntraModeY[( ( ( yPb >> 2 ) + j ) * _pic.Width4 ) + ( xPb >> 2 ) + i] = ( byte ) mode;
			}
		}
	}

	private int ParseIntraChromaPredMode()
	{
		if ( Bin(CabacContexts.IntraChromaPredMode) == 0 )
		{
			return 4;
		}

		return ( int ) _cabac.DecodeBypassBits(2);
	}

	/// <summary>Table 8-3: with 4:2:2 the chroma block is half as wide, so directions are remapped</summary>
	private static readonly int[] Mode422 =
	[
		0, 1, 2, 2, 2, 2, 3, 5, 7, 8, 10, 11, 13, 15, 16, 18, 19, 20, 21, 22, 23, 23, 24, 24, 25, 25, 26, 27, 27,
		28, 28, 29, 29, 30, 31
	];

	/// <summary>8.4.3</summary>
	private static int DeriveChromaMode(int intraChromaPredMode, int lumaMode, int chromaArrayType)
	{
		var mode = lumaMode;
		if ( intraChromaPredMode != 4 )
		{
			mode = ChromaModeCandidates[intraChromaPredMode];
			if ( mode == lumaMode )
			{
				mode = 34;
			}
		}

		return chromaArrayType == 2 ? Mode422[mode] : mode;
	}

	/// <summary>8-23 to 8-27: the three most probable modes</summary>
	private static (int C0, int C1, int C2) MpmCandidates(int candA, int candB)
	{
		if ( candA == candB )
		{
			return candA < 2
				? (0, 1, 26)
				: (candA, 2 + ( ( candA + 29 ) % 32 ), 2 + ( ( candA - 2 + 1 ) % 32 ));
		}

		if ( candA != 0 && candB != 0 )
		{
			return (candA, candB, 0);
		}

		return candA != 1 && candB != 1 ? (candA, candB, 1) : (candA, candB, 26);
	}

	/// <summary>8.4.2: most probable mode candidates from the left and above prediction blocks</summary>
	private int DeriveLumaMode(int xPb, int yPb, bool prevFlag, int mpmIdx, int remMode)
	{
		var candA = 1;
		if ( Available(xPb, yPb, xPb - 1, yPb) )
		{
			candA = _pic.IntraModeY[( ( yPb >> 2 ) * _pic.Width4 ) + ( ( xPb - 1 ) >> 2 )];
		}

		var candB = 1;
		var ctbTop = ( yPb >> _sps.Log2CtbSize ) << _sps.Log2CtbSize;
		if ( yPb - 1 >= ctbTop && Available(xPb, yPb, xPb, yPb - 1) )
		{
			candB = _pic.IntraModeY[( ( ( yPb - 1 ) >> 2 ) * _pic.Width4 ) + ( xPb >> 2 )];
		}

		var (c0, c1, c2) = MpmCandidates(candA, candB);

		if ( prevFlag )
		{
			return mpmIdx switch { 0 => c0, 1 => c1, _ => c2 };
		}

		if ( c0 > c1 )
		{
			( c0, c1 ) = ( c1, c0 );
		}

		if ( c0 > c2 )
		{
			( c0, c2 ) = ( c2, c0 );
		}

		if ( c1 > c2 )
		{
			( c1, c2 ) = ( c2, c1 );
		}

		var mode = remMode;
		if ( mode >= c0 )
		{
			mode++;
		}

		if ( mode >= c1 )
		{
			mode++;
		}

		if ( mode >= c2 )
		{
			mode++;
		}

		return mode;
	}

	// ---- transform tree and unit ----

	/// <summary>A node of the transform tree; the base is the position of the parent, used by 4x4 chroma</summary>
	private readonly record struct TuNode(int X0, int Y0, int XBase, int YBase, int Log2, int Depth, int BlkIdx);

	/// <summary>cbf_cb and cbf_cr; the second pair is the lower chroma block of 4:2:2</summary>
	private readonly record struct ChromaCbf(bool Cb, bool Cr, bool Cb2, bool Cr2);

	private void TransformTree(CuSyntax cu, TuNode node, int maxTrafoDepth, ChromaCbf parent)
	{
		var split = DecodeSplitTransform(cu, node, maxTrafoDepth);
		var cbf = ParseChromaCbf(node, parent, split);
		if ( split )
		{
			var half = 1 << ( node.Log2 - 1 );
			for ( var idx = 0; idx < 4; idx++ )
			{
				var child = new TuNode(node.X0 + ( ( idx & 1 ) * half ), node.Y0 + ( ( idx >> 1 ) * half),
					node.X0, node.Y0, node.Log2 - 1, node.Depth + 1, idx);
				TransformTree(cu, child, maxTrafoDepth, cbf);
			}

			return;
		}

		// Intra: cbf_luma is always coded
		var cbfLuma = Bin(CabacContexts.CbfLuma + ( node.Depth == 0 ? 1 : 0 )) == 1;
		TransformUnit(cu, node, cbfLuma, cbf);
	}

	private bool DecodeSplitTransform(CuSyntax cu, TuNode node, int maxTrafoDepth)
	{
		var (log2, depth) = (node.Log2, node.Depth);
		if ( log2 <= _sps.Log2MaxTbSize && log2 > _sps.Log2MinTbSize && depth < maxTrafoDepth &&
		     !( cu.PartNxN && depth == 0 ) )
		{
			return Bin(CabacContexts.SplitTransformFlag + 5 - log2) == 1;
		}

		return log2 > _sps.Log2MaxTbSize || ( cu.PartNxN && depth == 0 );
	}

	private ChromaCbf ParseChromaCbf(TuNode node, ChromaCbf parent, bool split)
	{
		if ( !_hasChroma )
		{
			return default;
		}

		if ( node.Log2 <= 2 )
		{
			// 4x4 luma blocks have no chroma flags of their own: they share the parent's
			return node.Depth > 0 ? parent : default;
		}

		// 4:2:2 has two chroma blocks per unit; a split unit above 8x8 hands the decision to its children
		var two = _sps.ChromaArrayType == 2 && ( !split || node.Log2 == 3 );
		var (cb, cb2) = ParseCbfPair(node, parent.Cb, two);
		var (cr, cr2) = ParseCbfPair(node, parent.Cr, two);
		return new ChromaCbf(cb, cr, cb2, cr2);
	}

	private (bool First, bool Second) ParseCbfPair(TuNode node, bool parentFlag, bool two)
	{
		if ( node.Depth != 0 && !parentFlag )
		{
			return (false, false);
		}

		var first = Bin(CabacContexts.CbfChroma + node.Depth) == 1;
		var second = two && Bin(CabacContexts.CbfChroma + node.Depth) == 1;
		return (first, second);
	}

	private void TransformUnit(CuSyntax cu, TuNode node, bool cbfLuma, ChromaCbf cbf)
	{
		var (x0, y0, xBase, yBase, log2, depth, blkIdx) = node;
		var log2C = Math.Max(2, log2 - 1);
		var chromaHere = _hasChroma && ( log2 > 2 || blkIdx == 3 );
		var tu = new TuSyntax
		{
			X = x0,
			Y = y0,
			Log2Size = log2,
			TrafoDepth = depth,
			BlkIdx = blkIdx,
			CbfLuma = cbfLuma,
			CbfCb = cbf.Cb,
			CbfCr = cbf.Cr,
			CbfCb2 = cbf.Cb2,
			CbfCr2 = cbf.Cr2,
			HasChroma = chromaHere,
			ChromaX = log2 > 2 ? x0 : xBase,
			ChromaY = log2 > 2 ? y0 : yBase,
			ChromaLog2Size = log2C
		};
		cu.Tus.Add(tu);

		var cbfChroma = _hasChroma && ( cbf.Cb || cbf.Cr || cbf.Cb2 || cbf.Cr2 );
		if ( !cbfLuma && !cbfChroma )
		{
			return;
		}

		ParseQpSyntax(cu, cbfChroma);
		if ( cbfLuma )
		{
			tu.Luma = ResidualCoding(cu, log2, 0, LumaModeAt(x0, y0));
		}

		if ( !chromaHere )
		{
			return;
		}

		tu.Cb = cbf.Cb ? ResidualCoding(cu, log2C, 1, cu.IntraChromaMode) : null;
		tu.Cb2 = cbf.Cb2 ? ResidualCoding(cu, log2C, 1, cu.IntraChromaMode) : null;
		tu.Cr = cbf.Cr ? ResidualCoding(cu, log2C, 2, cu.IntraChromaMode) : null;
		tu.Cr2 = cbf.Cr2 ? ResidualCoding(cu, log2C, 2, cu.IntraChromaMode) : null;
	}

	/// <summary>cu_qp_delta and cu_chroma_qp_offset, coded once per quantization group in the first TU with a cbf</summary>
	private void ParseQpSyntax(CuSyntax cu, bool cbfChroma)
	{
		if ( _pps.CuQpDeltaEnabled && !_isCuQpDeltaCoded )
		{
			_isCuQpDeltaCoded = true;
			_cuQpDeltaVal = ParseCuQpDelta();
		}

		if ( _header.CuChromaQpOffsetEnabled && cbfChroma && !cu.TransquantBypass &&
		     !_isCuChromaQpOffsetCoded )
		{
			ParseCuChromaQpOffset();
		}
	}

	private int LumaModeAt(int x, int y) => _pic.IntraModeY[( ( y >> 2 ) * _pic.Width4 ) + ( x >> 2 )];

	private int ParseCuQpDelta()
	{
		var value = 0;
		while ( value < 5 && Bin(CabacContexts.CuQpDeltaAbs + ( value == 0 ? 0 : 1 )) == 1 )
		{
			value++;
		}

		if ( value == 5 )
		{
			value += DecodeExpGolomb(0);
		}

		if ( value > 0 && _cabac.DecodeBypass() == 1 )
		{
			value = -value;
		}

		var half = _sps.QpBdOffsetY / 2;
		if ( value < -( 26 + half ) || value > 25 + half )
		{
			throw new InvalidDataException($"CuQpDeltaVal {value} is out of range");
		}

		return value;
	}

	private void ParseCuChromaQpOffset()
	{
		_isCuChromaQpOffsetCoded = true;
		if ( Bin(CabacContexts.CuChromaQpOffsetFlag) == 0 )
		{
			_cuQpOffsetCb = 0;
			_cuQpOffsetCr = 0;
			return;
		}

		var index = 0;
		var cMax = _pps.CbQpOffsetList.Length - 1;
		while ( index < cMax && Bin(CabacContexts.CuChromaQpOffsetIdx) == 1 )
		{
			index++;
		}

		_cuQpOffsetCb = _pps.CbQpOffsetList[index];
		_cuQpOffsetCr = _pps.CrQpOffsetList[index];
	}

	/// <summary>k-th order Exp-Golomb with bypass bins (9.3.3.5)</summary>
	private int DecodeExpGolomb(int k)
	{
		long value = 0;
		while ( _cabac.DecodeBypass() == 1 )
		{
			value += 1L << k;
			k++;
			if ( k > 31 )
			{
				throw new InvalidDataException("Exp-Golomb code is too long");
			}
		}

		if ( k > 0 )
		{
			value += _cabac.DecodeBypassBits(k);
		}

		if ( value > int.MaxValue )
		{
			throw new InvalidDataException("Exp-Golomb value out of range");
		}

		return ( int ) value;
	}

	// ---- residual coding (7.3.8.11) ----

	/// <summary>Per transform block state shared by the residual coding steps</summary>
	private sealed class ResidualState(int log2, int cIdx, int scanIdx)
	{
		public readonly int Log2 = log2;
		public readonly int CIdx = cIdx;
		public readonly int ScanIdx = scanIdx;
		public readonly int[] Coefficients = new int[1 << ( 2 * log2 )];
		public readonly int[] SigPositions = new int[16];
		public readonly bool[] Greater1 = new bool[16];
		public int C1 = 1;
	}

	/// <summary>Position of a 4x4 sub-block and which of its right and below neighbours are coded (bit 0 and 1)</summary>
	private readonly record struct SubBlock(int XS, int YS, int PrevCsbf);

	private readonly record struct GreaterInfo(int First, bool Two);

	/// <summary>Where the last significant coefficient is, in sub-blocks and inside its sub-block</summary>
	private readonly record struct LastCoefficient(int SbLog2, int LastSubBlock, int LastScanPos);

	private ResidualBlock ResidualCoding(CuSyntax cu, int log2, int cIdx, int predModeIntra)
	{
		var transformSkip = _pps.TransformSkipEnabled && !cu.TransquantBypass &&
		                    log2 <= _pps.Log2MaxTransformSkipSize &&
		                    Bin(cIdx == 0 ? CabacContexts.TransformSkipLuma : CabacContexts.TransformSkipChroma) == 1;
		var scanIdx = ScanIdxFor(log2, cIdx, predModeIntra);
		var st = new ResidualState(log2, cIdx, scanIdx);

		var (lastX, lastY) = ParseLastPosition(log2, cIdx);
		if ( scanIdx == ScanOrder.Vertical )
		{
			( lastX, lastY ) = ( lastY, lastX );
		}

		var sbLog2 = log2 - 2;
		var last = new LastCoefficient(sbLog2, ScanOrder.PositionOf(sbLog2, scanIdx, lastX >> 2, lastY >> 2),
			ScanOrder.PositionOf(2, scanIdx, lastX & 3, lastY & 3));
		var hideAllowed = _pps.SignDataHidingEnabled && !cu.TransquantBypass &&
		                  !( _sps.ImplicitRdpcmEnabled && transformSkip &&
		                     predModeIntra is 10 or 26 );
		var codedSubBlock = new bool[64];
		for ( var i = last.LastSubBlock; i >= 0; i-- )
		{
			ParseSubBlock(st, last, i, codedSubBlock, hideAllowed);
		}

		return new ResidualBlock
		{
			CIdx = cIdx,
			Log2Size = log2,
			Coefficients = st.Coefficients,
			TransformSkip = transformSkip,
			ScanIdx = scanIdx
		};
	}

	/// <summary>One 4x4 sub-block: coded flag, significance, greater-than flags, signs and levels</summary>
	private void ParseSubBlock(ResidualState st, LastCoefficient last, int i, bool[] codedSubBlock,
		bool hideAllowed)
	{
		var sbSize = 1 << last.SbLog2;
		var (xS, yS) = ScanOrder.At(last.SbLog2, st.ScanIdx, i);
		var right = xS < sbSize - 1 && codedSubBlock[( yS * 8 ) + xS + 1];
		var below = yS < sbSize - 1 && codedSubBlock[( ( yS + 1 ) * 8 ) + xS];
		var coded = ParseCodedSubBlockFlag(st, i, last.LastSubBlock, right || below, out var inferDc);
		codedSubBlock[( yS * 8 ) + xS] = coded;
		if ( !coded )
		{
			return;
		}

		var numSig = 0;
		var startN = 15;
		if ( i == last.LastSubBlock )
		{
			startN = last.LastScanPos - 1;
			st.SigPositions[numSig++] = last.LastScanPos;
		}

		var sb = new SubBlock(xS, yS, ( right ? 1 : 0 ) | ( below ? 2 : 0 ));
		numSig = ParseSigFlags(st, sb, startN, inferDc, numSig);
		if ( numSig == 0 )
		{
			return;
		}

		var greater = ParseGreaterFlags(st, i, numSig);
		ReadLevels(st, sb, numSig, greater, hideAllowed);
	}

	/// <summary>last_sig_coeff_x/y_prefix and suffix, before the swap for the vertical scan</summary>
	private (int X, int Y) ParseLastPosition(int log2, int cIdx)
	{
		var ctxOffset = cIdx == 0 ? ( 3 * ( log2 - 2 ) ) + ( ( log2 - 1 ) >> 2 ) : 15;
		var ctxShift = cIdx == 0 ? ( log2 + 1 ) >> 2 : log2 - 2;
		var cMax = ( log2 << 1 ) - 1;
		var prefixX = ParseLastPrefix(CabacContexts.LastSigCoeffXPrefix + ctxOffset, ctxShift, cMax);
		var prefixY = ParseLastPrefix(CabacContexts.LastSigCoeffYPrefix + ctxOffset, ctxShift, cMax);
		return (LastPosition(prefixX), LastPosition(prefixY));
	}

	private int ParseLastPrefix(int baseCtx, int ctxShift, int cMax)
	{
		var prefix = 0;
		while ( prefix < cMax && Bin(baseCtx + ( prefix >> ctxShift )) == 1 )
		{
			prefix++;
		}

		return prefix;
	}

	/// <param name="inferDc">Set when the DC flag of the sub-block can be inferred as significant</param>
	private bool ParseCodedSubBlockFlag(ResidualState st, int i, int lastSubBlock, bool neighbourCoded,
		out bool inferDc)
	{
		inferDc = false;
		if ( i >= lastSubBlock || i == 0 )
		{
			return true;
		}

		inferDc = true;
		var csbfCtx = ( neighbourCoded ? 1 : 0 ) + ( st.CIdx > 0 ? 2 : 0 );
		return Bin(CabacContexts.CodedSubBlockFlag + csbfCtx) == 1;
	}

	/// <returns>The new number of significant coefficients; their scan positions are in the state</returns>
	private int ParseSigFlags(ResidualState st, SubBlock sb, int startN, bool inferDc, int numSig)
	{
		for ( var n = startN; n >= 0; n-- )
		{
			bool sig;
			if ( n > 0 || !inferDc )
			{
				var (xP, yP) = ScanOrder.At(2, st.ScanIdx, n);
				sig = Bin(CabacContexts.SigCoeffFlag + SigCoeffCtx(st.Log2, st.CIdx, st.ScanIdx, sb, xP, yP)) == 1;
				if ( sig )
				{
					inferDc = false;
				}
			}
			else
			{
				sig = true; // the DC of a coded sub-block with no other coefficient
			}

			if ( sig )
			{
				st.SigPositions[numSig++] = n;
			}
		}

		return numSig;
	}

	private GreaterInfo ParseGreaterFlags(ResidualState st, int subBlockIdx, int numSig)
	{
		var chroma = st.CIdx > 0;
		var ctxSet = subBlockIdx == 0 || chroma ? 0 : 2;
		if ( st.C1 == 0 )
		{
			ctxSet++;
		}

		st.C1 = 1;
		var firstGreater1 = -1;
		var flags = Math.Min(numSig, 8);
		for ( var k = 0; k < flags; k++ )
		{
			var ctx = CabacContexts.CoeffAbsLevelGreater1 + ( ctxSet * 4 ) + st.C1 + ( chroma ? 16 : 0 );
			var flag = Bin(ctx) == 1;
			st.Greater1[k] = flag;
			if ( flag )
			{
				st.C1 = 0;
				if ( firstGreater1 < 0 )
				{
					firstGreater1 = k;
				}
			}
			else if ( st.C1 is > 0 and < 3 )
			{
				st.C1++;
			}
		}

		var greater2 = firstGreater1 >= 0 &&
		               Bin(CabacContexts.CoeffAbsLevelGreater2 + ctxSet + ( chroma ? 4 : 0 )) == 1;
		return new GreaterInfo(firstGreater1, greater2);
	}

	/// <summary>Signs and remaining levels of one sub-block, written into the coefficient matrix</summary>
	private void ReadLevels(ResidualState st, SubBlock sb, int numSig, GreaterInfo greater, bool hideAllowed)
	{
		var signHidden = hideAllowed && st.SigPositions[0] - st.SigPositions[numSig - 1] > 3;
		var signCount = numSig - ( signHidden ? 1 : 0 );
		var signBits = _cabac.DecodeBypassBits(signCount);
		var rice = 0;
		long sumAbs = 0;
		for ( var k = 0; k < numSig; k++ )
		{
			var abs = ReadLevel(st, k, greater, ref rice);
			sumAbs += abs;
			var negative = k < signCount && ( ( signBits >> ( signCount - 1 - k ) ) & 1 ) == 1;
			var value = ( int ) Math.Min(abs, int.MaxValue);
			st.Coefficients[CoefficientIndex(st, sb, st.SigPositions[k])] = negative ? -value : value;
		}

		if ( signHidden && ( sumAbs & 1 ) == 1 )
		{
			var index = CoefficientIndex(st, sb, st.SigPositions[numSig - 1]);
			st.Coefficients[index] = -st.Coefficients[index];
		}
	}

	private static int CoefficientIndex(ResidualState st, SubBlock sb, int scanPos)
	{
		var (px, py) = ScanOrder.At(2, st.ScanIdx, scanPos);
		return ( ( ( ( sb.YS << 2 ) + py ) << st.Log2 ) + ( sb.XS << 2 ) + px );
	}

	private long ReadLevel(ResidualState st, int k, GreaterInfo greater, ref int rice)
	{
		var baseLevel = 1 + ( k < 8 && st.Greater1[k] ? 1 : 0 ) + ( k == greater.First && greater.Two ? 1 : 0 );
		if ( baseLevel != LevelThreshold(k, greater.First) )
		{
			return baseLevel;
		}

		long abs = baseLevel + DecodeCoeffAbsLevelRemaining(rice);
		if ( abs > 3 * ( 1 << rice ) )
		{
			rice = Math.Min(rice + 1, 4);
		}

		return abs;
	}

	/// <summary>The base level at which coeff_abs_level_remaining is coded</summary>
	private static int LevelThreshold(int k, int firstGreater1)
	{
		if ( k >= 8 )
		{
			return 1;
		}

		return k == firstGreater1 ? 3 : 2;
	}

	private int LastPosition(int prefix)
	{
		if ( prefix <= 3 )
		{
			return prefix;
		}

		var bits = ( prefix >> 1 ) - 1;
		var suffix = ( int ) _cabac.DecodeBypassBits(bits);
		return ( ( 1 << bits ) * ( 2 + ( prefix & 1 ) ) ) + suffix;
	}

	/// <summary>7.4.9.11: intra blocks of 4x4 and 8x8 luma use a scan that follows the prediction direction</summary>
	private int ScanIdxFor(int log2, int cIdx, int predModeIntra)
	{
		if ( log2 == 2 || ( log2 == 3 && cIdx == 0 ) || ( log2 == 3 && _sps.ChromaArrayType == 3 ) )
		{
			if ( predModeIntra is >= 6 and <= 14 )
			{
				return ScanOrder.Vertical;
			}

			if ( predModeIntra is >= 22 and <= 30 )
			{
				return ScanOrder.Horizontal;
			}
		}

		return ScanOrder.Diagonal;
	}

	/// <summary>9.3.4.2.5, without the transform_skip_context extension</summary>
	private static int SigCoeffCtx(int log2, int cIdx, int scanIdx, SubBlock sb, int xP, int yP)
	{
		var sigCtx = SigCtxInSubBlock(log2, cIdx, scanIdx, sb, xP, yP);
		return cIdx == 0 ? sigCtx : 27 + sigCtx;
	}

	private static int SigCtxInSubBlock(int log2, int cIdx, int scanIdx, SubBlock sb, int xP, int yP)
	{
		if ( log2 == 2 )
		{
			return CtxIdxMap4X4[( yP << 2 ) + xP];
		}

		if ( sb.XS == 0 && sb.YS == 0 && xP == 0 && yP == 0 )
		{
			return 0;
		}

		var sigCtx = sb.PrevCsbf switch
		{
			0 => DiagonalCtx(xP + yP, 3),
			1 => DiagonalCtx(yP, 2),
			2 => DiagonalCtx(xP, 2),
			_ => 2
		};
		if ( cIdx > 0 )
		{
			return sigCtx + ( log2 == 3 ? 9 : 12 );
		}

		var notFirstSubBlock = sb.XS > 0 || sb.YS > 0 ? 3 : 0;
		return sigCtx + notFirstSubBlock + LumaSizeOffset(log2, scanIdx);
	}

	private static int LumaSizeOffset(int log2, int scanIdx)
	{
		if ( log2 != 3 )
		{
			return 21;
		}

		return scanIdx == 0 ? 9 : 15;
	}

	/// <summary>9.3.3.11: a Rice coded prefix with an Exp-Golomb escape</summary>
	private int DecodeCoeffAbsLevelRemaining(int rice)
	{
		var prefix = 0;
		while ( _cabac.DecodeBypass() == 1 )
		{
			prefix++;
			if ( prefix > 32 )
			{
				throw new InvalidDataException("coeff_abs_level_remaining prefix is too long");
			}
		}

		long value;
		if ( prefix <= 3 )
		{
			value = ( ( long ) prefix << rice ) + _cabac.DecodeBypassBits(rice);
		}
		else
		{
			var bits = prefix - 3 + rice;
			value = ( ( ( 1L << ( prefix - 3 ) ) + 3 - 1 ) << rice ) + _cabac.DecodeBypassBits(bits);
		}

		return ( int ) Math.Min(value, int.MaxValue);
	}

	/// <summary>Context 2 for position 0, 1 for the next ones below the limit, otherwise 0 (9.3.4.2.5)</summary>
	private static int DiagonalCtx(int position, int limit)
	{
		if ( position == 0 )
		{
			return 2;
		}

		return position < limit ? 1 : 0;
	}
}
