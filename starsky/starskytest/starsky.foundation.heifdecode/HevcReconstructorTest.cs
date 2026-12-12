using System;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;
using static starskytest.starsky.foundation.heifdecode.HevcHandWrittenStreams;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcReconstructorTest
{
	[TestMethod]
	[DataRow(0)] // transform skip rotation
	[DataRow(2)] // implicit rdpcm
	[DataRow(3)] // explicit rdpcm
	public void Reconstructor_SpsToolsOutsideSupport_AreRejected(int flagIndex)
	{
		var flags = new bool[9];
		flags[flagIndex] = true;
		var sps = Sps.Parse(SpsBytes(rangeFlags: flags));
		var pps = Pps.Parse(PpsBytes());
		Assert.ThrowsExactly<NotSupportedException>(() => ReconstructorOf(sps, pps));
	}

	[TestMethod]
	public void Reconstructor_CrossComponentPrediction_IsRejected()
	{
		var sps = Sps.Parse(SpsBytes());
		var pps = Pps.Parse(PpsBytes(crossComponent: true));
		Assert.ThrowsExactly<NotSupportedException>(() => ReconstructorOf(sps, pps));
	}

	[TestMethod]
	public void Reconstructor_Availability_FollowsTiles()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = 104, Height = 72 }));
		var withTiles = ReconstructorOf(sps, Pps.Parse(PpsBytes(tiles: true)));
		var withoutTiles = ReconstructorOf(sps, Pps.Parse(PpsBytes()));

		Assert.IsTrue(IsAvailable(withTiles, 0, 0)); // same tile as the current CTB 0
		Assert.IsFalse(IsAvailable(withTiles, 32, 0)); // next tile
		Assert.IsTrue(IsAvailable(withoutTiles, 32, 0));
	}

	private static bool IsAvailable(HevcReconstructor reconstructor, int x, int y)
	{
		const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		var type = typeof(HevcReconstructor);
		// every 4x4 block counts as decoded in slice address 0 (stored as address + 1)
		Array.Fill(( int[] ) type.GetField("_decodedSlice", flags)!.GetValue(reconstructor)!, 1);
		type.GetField("_currentCtb", flags)!.SetValue(reconstructor, 0);
		return ( bool ) type.GetMethod("IsAvailable", flags)!.Invoke(reconstructor, [x, y])!;
	}
}
