using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class NalUnitTest
{
	[TestMethod]
	public void Rbsp_PositionConversion_StopsAtLaterRemovedBytes()
	{
		var rbsp = new Rbsp([1, 2, 3, 4, 5, 6, 7], [5]);
		Assert.AreEqual(2, rbsp.UnescapedToEscaped(2));
		Assert.AreEqual(6, rbsp.UnescapedToEscaped(5));
		Assert.AreEqual(3, rbsp.EscapedToUnescaped(3));
		Assert.AreEqual(5, rbsp.EscapedToUnescaped(6));
	}
}
