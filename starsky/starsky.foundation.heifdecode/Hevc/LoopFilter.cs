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

	private static readonly int[] ChromaQpTable = [29, 30, 31, 32, 33, 33, 34, 34, 35, 35, 36, 36, 37, 37];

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
		var sps = c.Sps;
		var edges = vertical ? c.R.EdgeVertical : c.R.EdgeHorizontal;
		var w4 = c.R.Width4;
		var luma = c.Frame.Planes[0];
		var stride = c.Frame.Widths[0];
		for ( var y4 = 0; y4 < sps.Height >> 2; y4++ )
		{
			for ( var x4 = 0; x4 < w4; x4++ )
			{
				var x = x4 << 2;
				var y = y4 << 2;
				if ( !edges[( y4 * w4 ) + x4] || ( vertical ? x : y ) % 8 != 0 ||
				     !EdgeAllowed(c, x, y, vertical, out var slice) )
				{
					continue;
				}

				var px = vertical ? x - 1 : x;
				var py = vertical ? y : y - 1;
				var qpL = ( c.QpAt(x, y) + c.QpAt(px, py) + 1 ) >> 1;
				var bd = sps.BitDepthLuma;
				var beta = BetaTable[Math.Clamp(qpL + ( slice.BetaOffsetDiv2 << 1 ), 0, 51)] * ( 1 << ( bd - 8 ) );
				var tc = TcTable[Math.Clamp(qpL + 2 + ( slice.TcOffsetDiv2 << 1 ), 0, 53)] * ( 1 << ( bd - 8 ) );
				FilterLuma(luma, ( y * stride ) + x, vertical ? 1 : stride, vertical ? stride : 1, beta, tc,
					bd, !c.BypassAt(px, py), !c.BypassAt(x, y));
			}
		}

		if ( sps.ChromaArrayType == 0 )
		{
			return;
		}

		// chroma edges lie on an 8 sample chroma grid, in segments of 4 chroma samples
		var cw = c.Frame.Widths[1];
		var ch = c.Frame.Heights[1];
		for ( var yc = 0; yc < ch; yc += vertical ? 4 : 8 )
		{
			for ( var xc = 0; xc < cw; xc += vertical ? 8 : 4 )
			{
				var x = xc * sps.SubWidthC;
				var y = yc * sps.SubHeightC;
				if ( !edges[( ( y >> 2 ) * w4 ) + ( x >> 2 )] || ( vertical ? xc : yc ) == 0 ||
				     !EdgeAllowed(c, x, y, vertical, out var slice) )
				{
					continue;
				}

				var px = vertical ? x - 1 : x;
				var py = vertical ? y : y - 1;
				var qpAverage = ( c.QpAt(x, y) + c.QpAt(px, py) + 1 ) >> 1;
				for ( var cIdx = 1; cIdx <= 2; cIdx++ )
				{
					var qpi = qpAverage + ( cIdx == 1 ? c.Pps.CbQpOffset : c.Pps.CrQpOffset );
					var qpc = sps.ChromaArrayType == 1
						? ( qpi < 30 ? qpi : qpi >= 43 ? qpi - 6 : ChromaQpTable[qpi - 30] )
						: Math.Min(qpi, 51);
					var bd = sps.BitDepthChroma;
					var tc = TcTable[Math.Clamp(qpc + 2 + ( slice.TcOffsetDiv2 << 1 ), 0, 53)] * ( 1 << ( bd - 8 ) );
					FilterChroma(c.Frame.Planes[cIdx], ( yc * cw ) + xc, vertical ? 1 : cw, vertical ? cw : 1, tc,
						bd, !c.BypassAt(px, py), !c.BypassAt(x, y));
				}
			}
		}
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

	/// <param name="across">index step from p0 to q0 direction</param>
	/// <param name="along">index step to the next line of the segment</param>
	private static void FilterLuma(ushort[] s, int q0, int across, int along, int beta, int tc, int bitDepth,
		bool modifyP, bool modifyQ)
	{
		int P(int i, int k) => s[q0 + ( k * along ) - ( ( i + 1 ) * across )];
		int Q(int i, int k) => s[q0 + ( k * along ) + ( i * across )];

		var dp0 = Math.Abs(P(2, 0) - ( 2 * P(1, 0) ) + P(0, 0));
		var dp3 = Math.Abs(P(2, 3) - ( 2 * P(1, 3) ) + P(0, 3));
		var dq0 = Math.Abs(Q(2, 0) - ( 2 * Q(1, 0) ) + Q(0, 0));
		var dq3 = Math.Abs(Q(2, 3) - ( 2 * Q(1, 3) ) + Q(0, 3));
		var dpq0 = dp0 + dq0;
		var dpq3 = dp3 + dq3;
		if ( dpq0 + dpq3 >= beta )
		{
			return;
		}

		bool Strong(int k, int dpq) =>
			2 * dpq < ( beta >> 2 ) &&
			Math.Abs(P(3, k) - P(0, k)) + Math.Abs(Q(0, k) - Q(3, k)) < ( beta >> 3 ) &&
			Math.Abs(P(0, k) - Q(0, k)) < ( ( 5 * tc ) + 1 ) >> 1;

		var strong = Strong(0, dpq0) && Strong(3, dpq3);
		var sideThreshold = ( beta + ( beta >> 1 ) ) >> 3;
		var filterP = dp0 + dp3 < sideThreshold;
		var filterQ = dq0 + dq3 < sideThreshold;
		var max = ( 1 << bitDepth ) - 1;

		for ( var k = 0; k < 4; k++ )
		{
			var line = q0 + ( k * along );
			int p0 = P(0, k), p1 = P(1, k), p2 = P(2, k), p3 = P(3, k);
			int q0v = Q(0, k), q1 = Q(1, k), q2 = Q(2, k), q3 = Q(3, k);
			if ( strong )
			{
				if ( modifyP )
				{
					s[line - across] = ( ushort ) Math.Clamp(( p2 + ( 2 * p1 ) + ( 2 * p0 ) + ( 2 * q0v ) + q1 + 4 ) >> 3,
						p0 - ( 2 * tc ), p0 + ( 2 * tc ));
					s[line - ( 2 * across )] = ( ushort ) Math.Clamp(( p2 + p1 + p0 + q0v + 2 ) >> 2,
						p1 - ( 2 * tc ), p1 + ( 2 * tc ));
					s[line - ( 3 * across )] = ( ushort ) Math.Clamp(( ( 2 * p3 ) + ( 3 * p2 ) + p1 + p0 + q0v + 4 ) >> 3,
						p2 - ( 2 * tc ), p2 + ( 2 * tc ));
				}

				if ( modifyQ )
				{
					s[line] = ( ushort ) Math.Clamp(( p1 + ( 2 * p0 ) + ( 2 * q0v ) + ( 2 * q1 ) + q2 + 4 ) >> 3,
						q0v - ( 2 * tc ), q0v + ( 2 * tc ));
					s[line + across] = ( ushort ) Math.Clamp(( p0 + q0v + q1 + q2 + 2 ) >> 2,
						q1 - ( 2 * tc ), q1 + ( 2 * tc ));
					s[line + ( 2 * across )] = ( ushort ) Math.Clamp(( p0 + q0v + q1 + ( 3 * q2 ) + ( 2 * q3 ) + 4 ) >> 3,
						q2 - ( 2 * tc ), q2 + ( 2 * tc ));
				}

				continue;
			}

			var delta = ( ( 9 * ( q0v - p0 ) ) - ( 3 * ( q1 - p1 ) ) + 8 ) >> 4;
			if ( Math.Abs(delta) >= tc * 10 )
			{
				continue;
			}

			delta = Math.Clamp(delta, -tc, tc);
			if ( modifyP )
			{
				s[line - across] = ( ushort ) Math.Clamp(p0 + delta, 0, max);
				if ( filterP )
				{
					var dP = Math.Clamp(( ( ( ( p2 + p0 + 1 ) >> 1 ) - p1 ) + delta ) >> 1, -( tc >> 1 ), tc >> 1);
					s[line - ( 2 * across )] = ( ushort ) Math.Clamp(p1 + dP, 0, max);
				}
			}

			if ( modifyQ )
			{
				s[line] = ( ushort ) Math.Clamp(q0v - delta, 0, max);
				if ( filterQ )
				{
					var dQ = Math.Clamp(( ( ( ( q2 + q0v + 1 ) >> 1 ) - q1 ) - delta ) >> 1, -( tc >> 1 ), tc >> 1);
					s[line + across] = ( ushort ) Math.Clamp(q1 + dQ, 0, max);
				}
			}
		}
	}

	private static void FilterChroma(ushort[] s, int q0, int across, int along, int tc, int bitDepth,
		bool modifyP, bool modifyQ)
	{
		var max = ( 1 << bitDepth ) - 1;
		for ( var k = 0; k < 4; k++ )
		{
			var line = q0 + ( k * along );
			int p0 = s[line - across], p1 = s[line - ( 2 * across )];
			int q0v = s[line], q1 = s[line + across];
			var delta = Math.Clamp(( ( ( ( q0v - p0 ) << 2 ) + p1 - q1 ) + 4 ) >> 3, -tc, tc);
			if ( modifyP )
			{
				s[line - across] = ( ushort ) Math.Clamp(p0 + delta, 0, max);
			}

			if ( modifyQ )
			{
				s[line] = ( ushort ) Math.Clamp(q0v - delta, 0, max);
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

	private static void SaoCtb(Context c, SaoParams sao, int cIdx, int rs, ushort[] source)
	{
		var sps = c.Sps;
		var sw = cIdx == 0 ? 1 : sps.SubWidthC;
		var sh = cIdx == 0 ? 1 : sps.SubHeightC;
		var width = c.Frame.Widths[cIdx];
		var height = c.Frame.Heights[cIdx];
		var target = c.Frame.Planes[cIdx];
		var bitDepth = cIdx == 0 ? sps.BitDepthLuma : sps.BitDepthChroma;
		var max = ( 1 << bitDepth ) - 1;
		var ctbW = ( 1 << sps.Log2CtbSize ) / sw;
		var ctbH = ( 1 << sps.Log2CtbSize ) / sh;
		var x0 = ( rs % sps.PicWidthInCtbs ) * ctbW;
		var y0 = ( rs / sps.PicWidthInCtbs ) * ctbH;
		var offsets = sao.OffsetVal[cIdx];
		var band = sao.TypeIdx[cIdx] == SaoParams.Band;
		var bandTable = new int[32];
		if ( band )
		{
			for ( var k = 0; k < 4; k++ )
			{
				bandTable[( k + sao.BandPosition[cIdx] ) & 31] = k + 1;
			}
		}

		var dx = band ? 0 : EoDx[sao.EoClass[cIdx]];
		var dy = band ? 0 : EoDy[sao.EoClass[cIdx]];
		for ( var y = y0; y < Math.Min(y0 + ctbH, height); y++ )
		{
			for ( var x = x0; x < Math.Min(x0 + ctbW, width); x++ )
			{
				if ( c.BypassAt(x * sw, y * sh) )
				{
					continue;
				}

				var sample = source[( y * width ) + x];
				int offset;
				if ( band )
				{
					var idx = bandTable[sample >> ( bitDepth - 5 )];
					offset = idx == 0 ? 0 : offsets[idx - 1];
				}
				else
				{
					var ax = x + dx;
					var ay = y + dy;
					var bx = x - dx;
					var by = y - dy;
					if ( !NeighbourUsable(c, rs, x * sw, y * sh, ax * sw, ay * sh, width * sw, height * sh) ||
					     !NeighbourUsable(c, rs, x * sw, y * sh, bx * sw, by * sh, width * sw, height * sh) )
					{
						continue;
					}

					var edge = 2 + Math.Sign(sample - source[( ay * width ) + ax]) +
					           Math.Sign(sample - source[( by * width ) + bx]);
					edge = edge switch { 0 => 1, 1 => 2, 2 => 0, _ => edge };
					offset = edge == 0 ? 0 : offsets[edge - 1];
				}

				target[( y * width ) + x] = ( ushort ) Math.Clamp(sample + offset, 0, max);
			}
		}
	}

	/// <summary>Neighbour sample inside the picture and reachable under the slice and tile filter switches</summary>
	private static bool NeighbourUsable(Context c, int rs, int x, int y, int nx, int ny, int lumaWidth,
		int lumaHeight)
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
