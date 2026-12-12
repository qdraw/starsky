using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>ToneCurve: monotone spline tangents</summary>
[TestClass]
public sealed class ToneCurveTest
{
	[TestMethod]
	public void FritschCarlson_AtAPlateau_UsesAFlatTangent()
	{
		var slopes = ToneCurve.FritschCarlson([0, 1, 2, 3], [0, 1, 1, 2]);
		Assert.AreEqual(0, slopes[1]);
		Assert.AreEqual(0, slopes[2]);
	}
}
