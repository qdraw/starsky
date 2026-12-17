using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcTileLayoutTest
{
	private static readonly int[] Identity12 = [.. Enumerable.Range(0, 12)];
	private static readonly int[] UniformColumns = [0, 1, 2, 4];
	private static readonly int[] UniformRows = [0, 1, 3];
	private static readonly int[] UniformTileScan = [0, 1, 2, 3, 4, 8, 5, 9, 6, 7, 10, 11];
	private static readonly int[] ExplicitColumns = [0, 4, 9, 12];
	private static readonly int[] ExplicitRows = [0, 6, 8];

	// 104x72 with 32x32 CTBs: 4x3 CTBs
	private static Sps SpsOf(int width = 104, int height = 72) =>
		Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = width, Height = height }));

	[TestMethod]
	public void NoTiles_IsIdentity()
	{
		var layout = new TileLayout(SpsOf(),
			Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions())));
		Assert.AreEqual(1, layout.Columns);
		Assert.HasCount(12, layout.RsToTs);
		Assert.AreSequenceEqual(Identity12, layout.RsToTs);
		Assert.IsTrue(layout.TileIdTs.All(t => t == 0));
		Assert.AreEqual(0, layout.TileStartX(3));
	}

	[TestMethod]
	public void UniformTiles_ConvertBetweenRasterAndTileScan()
	{
		var layout = new TileLayout(SpsOf(),
			Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions { Tiles = true, UniformTiles = true })));
		// 3 columns of 1, 1 and 2 CTBs; 2 rows of 1 and 2 CTBs
		Assert.AreSequenceEqual(UniformColumns, layout.ColumnBoundary);
		Assert.AreSequenceEqual(UniformRows, layout.RowBoundary);
		// tile scan visits tile after tile: (0,0), (1,0), (2..3,0), then the lower row
		Assert.AreSequenceEqual(UniformTileScan, layout.TsToRs);
		for ( var rs = 0; rs < 12; rs++ )
		{
			Assert.AreEqual(rs, layout.TsToRs[layout.RsToTs[rs]]);
		}

		Assert.AreEqual(0, layout.TileIdRs(0));
		Assert.AreEqual(2, layout.TileIdRs(3));
		Assert.AreEqual(5, layout.TileIdRs(11));
		Assert.AreEqual(2, layout.TileStartX(2));
		Assert.AreEqual(2, layout.TileStartX(3));
		Assert.AreEqual(1, layout.TileStartX(1));
	}

	[TestMethod]
	public void ExplicitTiles_UsedWhenTheyFit()
	{
		// the options write column widths 4 and 5, row height 6 CTBs
		var sps = SpsOf(32 * 12, 32 * 8);
		var layout = new TileLayout(sps,
			Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions { Tiles = true })));
		Assert.AreSequenceEqual(ExplicitColumns, layout.ColumnBoundary);
		Assert.AreSequenceEqual(ExplicitRows, layout.RowBoundary);
	}

	[TestMethod]
	public void TilesThatDoNotFit_AreRejected()
	{
		var pps = Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions { Tiles = true }));
		// explicit widths 4+5 need at least 10 columns
		Assert.ThrowsExactly<InvalidDataException>(() => new TileLayout(SpsOf(32 * 9, 32 * 8), pps));
		// more tile columns than CTB columns
		var uniform = Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions { Tiles = true, UniformTiles = true }));
		Assert.ThrowsExactly<InvalidDataException>(() => new TileLayout(SpsOf(64, 64), uniform));
	}
}
