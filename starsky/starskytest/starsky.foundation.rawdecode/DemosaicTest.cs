using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Demosaic: bilinear interpolation</summary>
[TestClass]
public sealed class DemosaicTest
{
	[TestMethod]
	public void Demosaic_WhenAColourIsMissing_FillsItWithZero()
	{
		var rgb = Demosaic.Bilinear(new ushort[8 * 8], 8, 8, [0, 0, 0, 0]);
		Assert.AreEqual(0, rgb[1]);
	}
}
