using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Color;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class YuvImageTest
{
	[TestMethod]
	public void FromFrame_NoVui_HasNoStreamColour()
	{
		var sps = Sps.Parse(SyntheticHevc.Sps(new SpsOptions { Width = 64, Height = 64 }));
		var image = YuvImage.FromFrame(new FramePlanes(sps), sps);
		Assert.IsNull(image.StreamColour);
	}

	[TestMethod]
	public void FromFrame_VuiWithoutColourDescription_IsUnspecifiedMatrix()
	{
		var sps = HevcReconstructionTest.PictureOf(HevcTestStreams.A8BitWpp).Sps;
		Assert.IsNotNull(sps.Vui);
		Assert.IsFalse(sps.Vui.ColourDescriptionPresent);

		var image = YuvImage.FromFrame(new FramePlanes(sps), sps);

		Assert.AreEqual(2, image.StreamColour!.Value.MatrixCoefficients);
	}

	[TestMethod]
	public void FromFrame_VuiWithColourDescription_UsesItsMatrix()
	{
		var sps = HevcReconstructionTest.PictureOf(HevcTestStreams.EVui).Sps;

		var image = YuvImage.FromFrame(new FramePlanes(sps), sps);

		Assert.AreEqual(1, image.StreamColour!.Value.MatrixCoefficients);
		Assert.IsTrue(image.StreamColour.Value.FullRange);
	}

	[TestMethod]
	public void Blit_LumaOnlyTileInsideTheCanvas_CopiesLuma()
	{
		var canvas = new YuvImage(4, 4, false, 8, 8);
		var tile = new YuvImage(2, 2, false, 8, 8);
		Array.Fill(tile.Y, ( ushort ) 5);

		canvas.Blit(tile, 0, 0);

		Assert.AreEqual(5, canvas.Y[0]);
		Assert.AreEqual(5, canvas.Y[5]);
		Assert.AreEqual(0, canvas.Y[10]);
	}
}
