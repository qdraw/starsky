using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace starsky.foundation.rawdecode.Processing;

internal static class Demosaic
{
	/// <summary>Largest window (as a radius) searched for a missing colour</summary>
	private const int MaxRadius = 3;

	/// <summary>
	///     Bilinear interpolation: every missing channel is the mean of the nearest neighbours of
	///     that colour. Bayer always has each colour within the 3x3 window; X-Trans sometimes needs a
	///     larger one. Input must already be black-subtracted and white balanced.
	/// </summary>
	public static ushort[] Bilinear(ushort[] mosaic, int width, int height, byte[] cfa)
	{
		var plan = new Plan(mosaic, width, height, cfa);
		var rgb = new ushort[width * height * 3];
		Parallel.For(0, height, y =>
		{
			RawDeadline.Check();
			var row = new ushort[width * 3];
			plan.FillRow(y, 0, width, row);
			row.CopyTo(rgb, y * width * 3);
		});
		return rgb;
	}

	/// <summary>
	///     Interpolates one row at a time, so that a caller can colour convert a row and drop it
	///     instead of holding the whole demosaiced image
	/// </summary>
	internal sealed class Plan
	{
		private readonly Layout _layout;
		private readonly int[][][] _near;

		public Plan(ushort[] mosaic, int width, int height, byte[] cfa)
		{
			_layout = new Layout(mosaic, width, height, cfa, CfaLayout.Period(cfa));
			_near = NearOffsets(_layout.Period, cfa, width);
		}

		/// <summary>Writes the pixels x0 .. x0 + count - 1 of row y as r, g, b to the start of <paramref name="rgb" /></summary>
		public void FillRow(int y, int x0, int count, ushort[] rgb)
		{
			var width = _layout.Width;
			var interiorRow = y > 0 && y < _layout.Height - 1;
			for ( var x = x0; x < x0 + count; x++ )
			{
				var cell = CfaLayout.Cell(_layout.Period, x, y);
				var own = _layout.Cfa[cell];
				var o = ( x - x0 ) * 3;
				rgb[o + own] = _layout.Mosaic[( y * width ) + x];
				var interior = interiorRow && x > 0 && x < width - 1;
				for ( var c = 0; c < 3; c++ )
				{
					if ( c == own )
					{
						continue;
					}

					var offsets = _near[cell][c];
					rgb[o + c] = interior && offsets.Length > 0
						? Mean(_layout.Mosaic, ( y * width ) + x, offsets)
						: Interpolate(_layout, x, y, c);
				}
			}
		}

		/// <summary>The mean of the neighbours at the given offsets; the same sum and count as the window search</summary>
		private static ushort Mean(ushort[] mosaic, int index, int[] offsets)
		{
			var sum = 0;
			foreach ( var offset in offsets )
			{
				sum += mosaic[index + offset];
			}

			return ( ushort ) ( sum / offsets.Length );
		}

		/// <summary>
		///     Per cell of the pattern and colour: the index offsets of the neighbours in the 3x3
		///     window that have that colour. Away from the border these are all that is needed.
		/// </summary>
		private static int[][][] NearOffsets(int period, byte[] cfa, int width) =>
			Enumerable.Range(0, period * period).Select(cell => Enumerable.Range(0, 3).Select(colour =>
				NeighbourOffsets(period, cfa, cell, colour, width)).ToArray()).ToArray();

		private static int[] NeighbourOffsets(int period, byte[] cfa, int cell, int colour, int width)
		{
			int cx = cell % period, cy = cell / period;
			var result = new List<int>();
			for ( var dy = -1; dy <= 1; dy++ )
			{
				for ( var dx = -1; dx <= 1; dx++ )
				{
					var neighbour = CfaLayout.Cell(period, cx + dx + period, cy + dy + period);
					if ( cfa[neighbour] == colour )
					{
						result.Add(( dy * width ) + dx);
					}
				}
			}

			return result.ToArray();
		}

		/// <summary>Grows the window until it contains the colour; 0 when it never does</summary>
		private static ushort Interpolate(Layout layout, int x, int y, int colour)
		{
			for ( var radius = 1; radius <= MaxRadius; radius++ )
			{
				var (sum, count) = Average(layout, x, y, radius, colour);
				if ( count > 0 )
				{
					return ( ushort ) ( sum / count );
				}
			}

			return 0;
		}

		private static (int sum, int count) Average(Layout layout, int x, int y, int radius, int colour)
		{
			var sum = 0;
			var count = 0;
			var yEnd = Math.Min(layout.Height - 1, y + radius);
			var xEnd = Math.Min(layout.Width - 1, x + radius);
			for ( var yy = Math.Max(0, y - radius); yy <= yEnd; yy++ )
			{
				for ( var xx = Math.Max(0, x - radius); xx <= xEnd; xx++ )
				{
					if ( layout.Cfa[CfaLayout.Cell(layout.Period, xx, yy)] == colour )
					{
						sum += layout.Mosaic[( yy * layout.Width ) + xx];
						count++;
					}
				}
			}

			return (sum, count);
		}
	}

	private readonly record struct Layout(ushort[] Mosaic, int Width, int Height, byte[] Cfa,
		int Period);
}
