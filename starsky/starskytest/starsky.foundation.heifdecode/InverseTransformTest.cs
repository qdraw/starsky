using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class InverseTransformTest
{
	[TestMethod]
	public void InverseTransform_AllZeroCoefficients_GiveZeroResidual()
	{
		var residual = new int[16];
		Array.Fill(residual, 7);
		InverseTransform.Apply(new int[16], 2, false, false, 8, residual, new int[16]);
		Assert.IsTrue(Array.TrueForAll(residual, v => v == 0));
	}
}
