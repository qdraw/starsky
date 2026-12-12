using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;
using static starskytest.starsky.foundation.heifdecode.HevcHandWrittenStreams;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class PpsTest
{
	[TestMethod]
	[DataRow(true, false, false, 0)]
	[DataRow(false, true, false, 0)]
	[DataRow(false, false, true, 0)]
	[DataRow(false, false, false, 1)]
	[DataRow(false, false, false, 0)]
	public void Pps_OtherExtensions_AreNoted(bool multilayer, bool threeD, bool scc, int other)
	{
		var pps = Pps.Parse(PpsBytes(extension: ( multilayer, threeD, scc, other )));
		Assert.AreEqual(multilayer || threeD || scc || other != 0, pps.HasOtherExtensions);
	}
}
