using System;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>In-loop filters of H.265 8.7: deblocking, then sample adaptive offset</summary>
internal static class LoopFilter
{
	private static readonly byte[] BetaTable =
	[
		0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20,
		22, 24, 26, 28, 30, 32, 34, 36, 38, 40, 42, 44, 46, 48, 50, 52, 54, 56, 58, 60, 62, 64
	];

	private static readonly byte[] TcTable =
	[
		0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3,
		3, 3, 4, 4, 4, 5, 5, 6, 6, 7, 8, 9, 10, 11, 13, 14, 16, 18, 20, 22, 24
	];


	public static void Apply(Sps sps, Pps pps, HevcReconstructor r)
	{
		var ctx = new Context(sps, pps, r);
		Deblock(ctx, true);
		Deblock(ctx, false);
		if ( sps.SaoEnabled )
		{
			Sao(ctx);
		}
	}

	private sealed class Context(Sps sps, Pps pps, HevcReconstructor r)
	{
		public readonly Sps Sps = sps;
		public readonly Pps Pps = pps;
		public readonly HevcReconstructor R = r;
		public readonly TileLayout Layout = new(sps, pps);
		public FramePlanes Frame => R.Frame;

		public int CtbOf(int x, int y) =>
			( ( y >> Sps.Log2CtbSize ) * Sps.PicWidthInCtbs ) + ( x >> Sps.Log2CtbSize );

		public int QpAt(int x, int y) =>
			R.QpY[( ( y >> Sps.Log2MinCbSize ) * R.MinCbWidth ) + ( x >> Sps.Log2MinCbSize )];

		public bool BypassAt(int x, int y) =>
			R.Bypass[( ( y >> Sps.Log2MinCbSize ) * R.MinCbWidth ) + ( x >> Sps.Log2MinCbSize )];
	}

	// ---- deblocking (8.7.2); every edge of an intra picture has bS 2 ----

	private static void Deblock(Context c, bool vertical)
	{
		var edges = vertical ? c.R.EdgeVertical : c.R.EdgeHorizontal;
		DeblockLuma(c, vertical, edges);
		if ( c.Sps.ChromaArrayType != 0 )
		{
			DeblockChroma(c, vertical, edges);
		}
	}

	private static void DeblockLuma(Context c, bool vertical, bool[] edges)
	{
		for ( var y4 = 0; y4 < c.Sps.Height >> 2; y4++ )
		{
			HeifDeadline.Check();
			for ( var x4 = 0; x4 < c.R.Width4; x4++ )
			{
				if ( edges[( y4 * c.R.Width4 ) + x4] )
				{
					DeblockLumaEdge(c, vertical, x4 << 2, y4 << 2);
				}
			}
		}
	}

	private static void DeblockLumaEdge(Context c, bool vertical, int x, int y)
	{
		// luma edges lie on an 8 sample grid
		if ( ( vertical ? x : y ) % 8 != 0 || !EdgeAllowed(c, x, y, vertical, out var slice) )
		{
			return;
		}

		var bd = c.Sps.BitDepthLuma;
		var stride = c.Frame.Widths[0];
		var px = vertical ? x - 1 : x;
		var py = vertical ? y : y - 1;
		var qpL = ( c.QpAt(x, y) + c.QpAt(px, py) + 1 ) >> 1;
		var beta = BetaTable[Math.Clamp(qpL + ( slice.BetaOffsetDiv2 << 1 ), 0, 51)] * ( 1 << ( bd - 8 ) );
		var tc = TcTable[Math.Clamp(qpL + 2 + ( slice.TcOffsetDiv2 << 1 ), 0, 53)] * ( 1 << ( bd - 8 ) );
		var segment = new Segment(c.Frame.Planes[0], ( y * stride ) + x, vertical ? 1 : stride,
			vertical ? stride : 1);
		FilterLuma(segment, beta, new EdgeParams(tc, bd, !c.BypassAt(px, py), !c.BypassAt(x, y)));
	}

	/// <summary>Chroma edges lie on an 8 sample chroma grid, in segments of 4 chroma samples</summary>
	private static void DeblockChroma(Context c, bool vertical, bool[] edges)
	{
		var cw = c.Frame.Widths[1];
		var ch = c.Frame.Heights[1];
		for ( var yc = 0; yc < ch; yc += vertical ? 4 : 8 )
		{
			for ( var xc = 0; xc < cw; xc += vertical ? 8 : 4 )
			{
				DeblockChromaEdge(c, vertical, edges, xc, yc);
			}
		}
	}

	private static void DeblockChromaEdge(Context c, bool vertical, bool[] edges, int xc, int yc)
	{
		var x = xc * c.Sps.SubWidthC;
		var y = yc * c.Sps.SubHeightC;
		if ( !edges[( ( y >> 2 ) * c.R.Width4 ) + ( x >> 2 )] || ( vertical ? xc : yc ) == 0 ||
		     !EdgeAllowed(c, x, y, vertical, out var slice) )
		{
			return;
		}

		var px = vertical ? x - 1 : x;
		var py = vertical ? y : y - 1;
		var qpAverage = ( c.QpAt(x, y) + c.QpAt(px, py) + 1 ) >> 1;
		var modify = new EdgeSides(!c.BypassAt(px, py), !c.BypassAt(x, y));
		for ( var cIdx = 1; cIdx <= 2; cIdx++ )
		{
			DeblockChromaPlane(c, vertical, ( xc, yc ), ( cIdx, qpAverage, slice ), modify);
		}
	}

	private readonly record struct EdgeSides(bool ModifyP, bool ModifyQ);

	private static void DeblockChromaPlane(Context c, bool vertical, ( int Xc, int Yc ) at,
		( int CIdx, int QpAverage, SliceHeader Slice ) edge, EdgeSides modify)
	{
		var sps = c.Sps;
		var cw = c.Frame.Widths[1];
		var qpi = edge.QpAverage + ( edge.CIdx == 1 ? c.Pps.CbQpOffset : c.Pps.CrQpOffset );
		var qpc = sps.ChromaArrayType == 1 ? HevcReconstructor.MapChromaQp(qpi) : Math.Min(qpi, 51);
		var bd = sps.BitDepthChroma;
		var tc = TcTable[Math.Clamp(qpc + 2 + ( edge.Slice.TcOffsetDiv2 << 1 ), 0, 53)] * ( 1 << ( bd - 8 ) );
		var segment = new Segment(c.Frame.Planes[edge.CIdx], ( at.Yc * cw ) + at.Xc, vertical ? 1 : cw,
			vertical ? cw : 1);
		FilterChroma(segment, new EdgeParams(tc, bd, modify.ModifyP, modify.ModifyQ));
	}

	/// <summary>filterEdgeFlag of 8.7.2.3 plus the slice's deblocking switch</summary>
	private static bool EdgeAllowed(Context c, int x, int y, bool vertical, out SliceHeader slice)
	{
		var q = c.CtbOf(x, y);
		slice = c.R.CtbSlice[q]!;
		if ( slice.DeblockingFilterDisabled )
		{
			return false;
		}

		var px = vertical ? x - 1 : x;
		var py = vertical ? y : y - 1;
		if ( px < 0 || py < 0 )
		{
			return false;
		}

		var p = c.CtbOf(px, py);
		if ( p == q )
		{
			return true;
		}

		if ( c.R.CtbSliceAddr[p] != c.R.CtbSliceAddr[q] && !slice.LoopFilterAcrossSlicesEnabled )
		{
			return false;
		}

		return c.Pps.LoopFilterAcrossTilesEnabled || c.Layout.TileIdRs(p) == c.Layout.TileIdRs(q);
	}

	/// <summary>Four lines of samples across one edge</summary>
	/// <param name="Across">index step from p0 to q0 direction</param>
	/// <param name="Along">index step to the next line of the segment</param>
	private readonly record struct Segment(ushort[] S, int Q0, int Across, int Along)
	{
		public int P(int i, int k) => S[Q0 + ( k * Along ) - ( ( i + 1 ) * Across )];
		public int Q(int i, int k) => S[Q0 + ( k * Along ) + ( i * Across )];
		public int Line(int k) => Q0 + ( k * Along );
	}

	private readonly record struct EdgeParams(int Tc, int BitDepth, bool ModifyP, bool ModifyQ);

	private static void FilterLuma(Segment g, int beta, EdgeParams e)
	{
		var dp0 = Math.Abs(g.P(2, 0) - ( 2 * g.P(1, 0) ) + g.P(0, 0));
		var dp3 = Math.Abs(g.P(2, 3) - ( 2 * g.P(1, 3) ) + g.P(0, 3));
		var dq0 = Math.Abs(g.Q(2, 0) - ( 2 * g.Q(1, 0) ) + g.Q(0, 0));
		var dq3 = Math.Abs(g.Q(2, 3) - ( 2 * g.Q(1, 3) ) + g.Q(0, 3));
		if ( dp0 + dq0 + dp3 + dq3 >= beta )
		{
			return;
		}

		var strong = StrongDecision(g, beta, e.Tc, 0, dp0 + dq0) && StrongDecision(g, beta, e.Tc, 3, dp3 + dq3);
		var sideThreshold = ( beta + ( beta >> 1 ) ) >> 3;
		var filterP = dp0 + dp3 < sideThreshold;
		var filterQ = dq0 + dq3 < sideThreshold;
		for ( var k = 0; k < 4; k++ )
		{
			if ( strong )
			{
				StrongLine(g, k, e);
			}
			else
			{
				NormalLine(g, k, e, filterP, filterQ);
			}
		}
	}

	private static bool StrongDecision(Segment g, int beta, int tc, int k, int dpq) =>
		2 * dpq < ( beta >> 2 ) &&
		Math.Abs(g.P(3, k) - g.P(0, k)) + Math.Abs(g.Q(0, k) - g.Q(3, k)) < ( beta >> 3 ) &&
		Math.Abs(g.P(0, k) - g.Q(0, k)) < ( ( 5 * tc ) + 1 ) >> 1;

	private static void StrongLine(Segment g, int k, EdgeParams e)
	{
		var s = g.S;
		var line = g.Line(k);
		var across = g.Across;
		var tc2 = 2 * e.Tc;
		int p0 = g.P(0, k), p1 = g.P(1, k), p2 = g.P(2, k), p3 = g.P(3, k);
		int q0 = g.Q(0, k), q1 = g.Q(1, k), q2 = g.Q(2, k), q3 = g.Q(3, k);
		if ( e.ModifyP )
		{
			s[line - across] = ( ushort ) Math.Clamp(( p2 + ( 2 * p1 ) + ( 2 * p0 ) + ( 2 * q0 ) + q1 + 4 ) >> 3,
				p0 - tc2, p0 + tc2);
			s[line - ( 2 * across )] = ( ushort ) Math.Clamp(( p2 + p1 + p0 + q0 + 2 ) >> 2, p1 - tc2, p1 + tc2);
			s[line - ( 3 * across )] = ( ushort ) Math.Clamp(( ( 2 * p3 ) + ( 3 * p2 ) + p1 + p0 + q0 + 4 ) >> 3,
				p2 - tc2, p2 + tc2);
		}

		if ( e.ModifyQ )
		{
			s[line] = ( ushort ) Math.Clamp(( p1 + ( 2 * p0 ) + ( 2 * q0 ) + ( 2 * q1 ) + q2 + 4 ) >> 3,
				q0 - tc2, q0 + tc2);
			s[line + across] = ( ushort ) Math.Clamp(( p0 + q0 + q1 + q2 + 2 ) >> 2, q1 - tc2, q1 + tc2);
			s[line + ( 2 * across )] = ( ushort ) Math.Clamp(( p0 + q0 + q1 + ( 3 * q2 ) + ( 2 * q3 ) + 4 ) >> 3,
				q2 - tc2, q2 + tc2);
		}
	}

	private static void NormalLine(Segment g, int k, EdgeParams e, bool filterP, bool filterQ)
	{
		var s = g.S;
		var line = g.Line(k);
		var across = g.Across;
		var tc = e.Tc;
		var max = ( 1 << e.BitDepth ) - 1;
		int p0 = g.P(0, k), p1 = g.P(1, k), p2 = g.P(2, k);
		int q0 = g.Q(0, k), q1 = g.Q(1, k), q2 = g.Q(2, k);
		var delta = ( ( 9 * ( q0 - p0 ) ) - ( 3 * ( q1 - p1 ) ) + 8 ) >> 4;
		if ( Math.Abs(delta) >= tc * 10 )
		{
			return;
		}

		delta = Math.Clamp(delta, -tc, tc);
		if ( e.ModifyP )
		{
			s[line - across] = ( ushort ) Math.Clamp(p0 + delta, 0, max);
			if ( filterP )
			{
				var dP = Math.Clamp(( ( ( ( p2 + p0 + 1 ) >> 1 ) - p1 ) + delta ) >> 1, -( tc >> 1 ), tc >> 1);
				s[line - ( 2 * across )] = ( ushort ) Math.Clamp(p1 + dP, 0, max);
			}
		}

		if ( e.ModifyQ )
		{
			s[line] = ( ushort ) Math.Clamp(q0 - delta, 0, max);
			if ( filterQ )
			{
				var dQ = Math.Clamp(( ( ( ( q2 + q0 + 1 ) >> 1 ) - q1 ) - delta ) >> 1, -( tc >> 1 ), tc >> 1);
				s[line + across] = ( ushort ) Math.Clamp(q1 + dQ, 0, max);
			}
		}
	}

	private static void FilterChroma(Segment g, EdgeParams e)
	{
		var max = ( 1 << e.BitDepth ) - 1;
		for ( var k = 0; k < 4; k++ )
		{
			var line = g.Line(k);
			int p0 = g.P(0, k), p1 = g.P(1, k);
			int q0 = g.Q(0, k), q1 = g.Q(1, k);
			var delta = Math.Clamp(( ( ( ( q0 - p0 ) << 2 ) + p1 - q1 ) + 4 ) >> 3, -e.Tc, e.Tc);
			if ( e.ModifyP )
			{
				g.S[line - g.Across] = ( ushort ) Math.Clamp(p0 + delta, 0, max);
			}

			if ( e.ModifyQ )
			{
				g.S[line] = ( ushort ) Math.Clamp(q0 - delta, 0, max);
			}
		}
	}

	// ---- sample adaptive offset (8.7.3) ----

	private static readonly int[] EoDx = [-1, 0, -1, 1];
	private static readonly int[] EoDy = [0, -1, -1, -1];

	private static void Sao(Context c)
	{
		var sps = c.Sps;
		var planes = c.Frame.Planes;
		var deblocked = new ushort[planes.Length][];
		for ( var i = 0; i < planes.Length; i++ )
		{
			deblocked[i] = ( ushort[] ) planes[i].Clone();
		}

		for ( var rs = 0; rs < sps.PicSizeInCtbs; rs++ )
		{
			HeifDeadline.Check();
			var sao = c.R.CtbSao[rs];
			if ( sao == null )
			{
				continue;
			}

			for ( var cIdx = 0; cIdx < planes.Length; cIdx++ )
			{
				if ( sao.TypeIdx[cIdx] != SaoParams.None )
				{
					SaoCtb(c, sao, cIdx, rs, deblocked[cIdx]);
				}
			}
		}
	}

	/// <summary>Geometry and parameters of one plane of one CTB</summary>
	private readonly record struct SaoBlock(int Rs, int CIdx, int Width, int Height, int Sw, int Sh, int BitDepth,
		int[] Offsets);

	/// <summary>Band offset (a table from band to offset index) or edge offset (a direction)</summary>
	private readonly record struct SaoMode(int[]? BandTable, int Dx, int Dy);

	private static void SaoCtb(Context c, SaoParams sao, int cIdx, int rs, ushort[] source)
	{
		var sps = c.Sps;
		var sw = cIdx == 0 ? 1 : sps.SubWidthC;
		var sh = cIdx == 0 ? 1 : sps.SubHeightC;
		var block = new SaoBlock(rs, cIdx, c.Frame.Widths[cIdx], c.Frame.Heights[cIdx], sw, sh,
			cIdx == 0 ? sps.BitDepthLuma : sps.BitDepthChroma, sao.OffsetVal[cIdx]);
		var ctbW = ( 1 << sps.Log2CtbSize ) / sw;
		var ctbH = ( 1 << sps.Log2CtbSize ) / sh;
		var x0 = ( rs % sps.PicWidthInCtbs ) * ctbW;
		var y0 = ( rs / sps.PicWidthInCtbs ) * ctbH;
		var mode = SaoModeOf(sao, cIdx);
		for ( var y = y0; y < Math.Min(y0 + ctbH, block.Height); y++ )
		{
			for ( var x = x0; x < Math.Min(x0 + ctbW, block.Width); x++ )
			{
				SaoSample(c, block, mode, source, ( x, y ));
			}
		}
	}

	private static SaoMode SaoModeOf(SaoParams sao, int cIdx)
	{
		if ( sao.TypeIdx[cIdx] != SaoParams.Band )
		{
			return new SaoMode(null, EoDx[sao.EoClass[cIdx]], EoDy[sao.EoClass[cIdx]]);
		}

		var bandTable = new int[32];
		for ( var k = 0; k < 4; k++ )
		{
			bandTable[( k + sao.BandPosition[cIdx] ) & 31] = k + 1;
		}

		return new SaoMode(bandTable, 0, 0);
	}

	private static void SaoSample(Context c, SaoBlock block, SaoMode mode, ushort[] source,
		( int X, int Y ) at)
	{
		if ( c.BypassAt(at.X * block.Sw, at.Y * block.Sh) )
		{
			return;
		}

		var index = ( at.Y * block.Width ) + at.X;
		var sample = source[index];
		var offset = mode.BandTable != null
			? BandOffset(block, mode.BandTable, sample)
			: EdgeOffset(c, block, source, at.X, at.Y, mode.Dx, mode.Dy);
		if ( offset is { } value )
		{
			c.Frame.Planes[block.CIdx][index] =
				( ushort ) Math.Clamp(sample + value, 0, ( 1 << block.BitDepth ) - 1);
		}
	}

	private static int? BandOffset(SaoBlock b, int[] bandTable, int sample)
	{
		var idx = bandTable[sample >> ( b.BitDepth - 5 )];
		return idx == 0 ? 0 : b.Offsets[idx - 1];
	}

	/// <returns>null when a neighbour is unusable and the sample stays as it is</returns>
	private static int? EdgeOffset(Context c, SaoBlock b, ushort[] source, int x, int y, int dx, int dy)
	{
		var ax = x + dx;
		var ay = y + dy;
		var bx = x - dx;
		var by = y - dy;
		if ( !NeighbourUsable(c, b.Rs, ax * b.Sw, ay * b.Sh, b.Width * b.Sw, b.Height * b.Sh) ||
		     !NeighbourUsable(c, b.Rs, bx * b.Sw, by * b.Sh, b.Width * b.Sw, b.Height * b.Sh) )
		{
			return null;
		}

		var sample = source[( y * b.Width ) + x];
		var edge = 2 + Math.Sign(sample - source[( ay * b.Width ) + ax]) +
		           Math.Sign(sample - source[( by * b.Width ) + bx]);
		edge = edge switch { 0 => 1, 1 => 2, 2 => 0, _ => edge };
		return edge == 0 ? 0 : b.Offsets[edge - 1];
	}

	/// <summary>Neighbour sample inside the picture and reachable under the slice and tile filter switches</summary>
	private static bool NeighbourUsable(Context c, int rs, int nx, int ny, int lumaWidth, int lumaHeight)
	{
		if ( nx < 0 || ny < 0 || nx >= lumaWidth || ny >= lumaHeight )
		{
			return false;
		}

		var n = c.CtbOf(nx, ny);
		if ( n == rs )
		{
			return true;
		}

		if ( c.R.CtbSliceAddr[n] != c.R.CtbSliceAddr[rs] )
		{
			var later = c.Layout.RsToTs[n] > c.Layout.RsToTs[rs] ? n : rs;
			if ( !c.R.CtbSlice[later]!.LoopFilterAcrossSlicesEnabled )
			{
				return false;
			}
		}

		return c.Pps.LoopFilterAcrossTilesEnabled || c.Layout.TileIdRs(n) == c.Layout.TileIdRs(rs);
	}
}
