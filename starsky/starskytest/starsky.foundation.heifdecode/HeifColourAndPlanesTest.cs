using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Color;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>Transforms, plane copying and colour matrices on tiny hand-made pixels</summary>
[TestClass]
public sealed class HeifColourAndPlanesTest
{
	// 3 wide, 2 high, one channel:  1 2 3 / 4 5 6
	private static readonly byte[] Pixels = [1, 2, 3, 4, 5, 6];

	[TestMethod]
	[DataRow(0, new byte[] { 1, 2, 3, 4, 5, 6 }, 3, 2)]
	[DataRow(1, new byte[] { 3, 6, 2, 5, 1, 4 }, 2, 3)]
	[DataRow(2, new byte[] { 6, 5, 4, 3, 2, 1 }, 3, 2)]
	[DataRow(3, new byte[] { 4, 1, 5, 2, 6, 3 }, 2, 3)]
	[DataRow(4, new byte[] { 1, 2, 3, 4, 5, 6 }, 3, 2)] // four quarter turns are none
	public void Rotate_QuarterTurns(int turns, byte[] expected, int width, int height)
	{
		var result = ImageTransforms.Apply(Pixels, 3, 2, 1, [new ImageRotation(turns)]);
		Assert.AreSequenceEqual(expected, result.Pixels);
		Assert.AreEqual((width, height), (result.Width, result.Height));
	}

	[TestMethod]
	[DataRow(0, new byte[] { 3, 2, 1, 6, 5, 4 })]
	[DataRow(1, new byte[] { 4, 5, 6, 1, 2, 3 })]
	public void Mirror_Axis(int axis, byte[] expected)
	{
		var result = ImageTransforms.Apply(Pixels, 3, 2, 1, [new ImageMirror(axis)]);
		Assert.AreSequenceEqual(expected, result.Pixels);
	}

	[TestMethod]
	public void Apply_AppliesTheListedOrderAndIgnoresOtherProperties()
	{
		var clap = new CleanAperture(2, 1, 1, 1, 0, 1, 0, 1);
		var result = ImageTransforms.Apply(Pixels, 3, 2, 1,
			[new UnknownProperty("abcd"), clap, new ImageRotation(1)]);

		// the crop keeps "1 2", the rotation turns that row into a column: 2 on top of 1
		Assert.AreSequenceEqual(new byte[] { 2, 1 }, result.Pixels);
		Assert.AreEqual((1, 2), (result.Width, result.Height));
	}

	[TestMethod]
	public void Crop_ZeroDenominator_IsRejected()
	{
		var clap = new CleanAperture(2, 0, 1, 1, 0, 1, 0, 1);
		Assert.ThrowsExactly<InvalidDataException>(() => ImageTransforms.Apply(Pixels, 3, 2, 1, [clap]));
	}

	[TestMethod]
	[DataRow(5u, 1u, 1u, 1u)] // wider than the image
	[DataRow(0u, 1u, 1u, 1u)] // empty
	[DataRow(2u, 1u, 3u, 1u)] // higher than the image
	public void Crop_OutsideTheImage_IsRejected(uint wn, uint wd, uint hn, uint hd)
	{
		var clap = new CleanAperture(wn, wd, hn, hd, 0, 1, 0, 1);
		Assert.ThrowsExactly<InvalidDataException>(() => ImageTransforms.Apply(Pixels, 3, 2, 1, [clap]));
	}

	[TestMethod]
	public void Blit_ClipsWhatLiesOutsideTheCanvas()
	{
		var canvas = new YuvImage(6, 6, true, 8, 8);
		var tile = new YuvImage(4, 4, true, 8, 8);
		Array.Fill(tile.Y, ( ushort ) 9);
		Array.Fill(tile.Cb!, ( ushort ) 7);

		canvas.Blit(tile, 4, 4);

		Assert.AreEqual(9, canvas.Y[( 5 * 6 ) + 5]);
		Assert.AreEqual(0, canvas.Y[( 3 * 6 ) + 5]);
		Assert.AreEqual(7, canvas.Cb![( 2 * 3 ) + 2]);
	}

	[TestMethod]
	public void Blit_TileOutsideTheCanvas_ChangesNothing()
	{
		var canvas = new YuvImage(4, 4, false, 8, 8);
		var tile = new YuvImage(4, 4, false, 8, 8);
		Array.Fill(tile.Y, ( ushort ) 9);

		canvas.Blit(tile, 4, 0);

		Assert.IsTrue(canvas.Y.All(v => v == 0));
	}

	[TestMethod]
	public void Blit_ChromaWithoutChroma_AndOddOffsets_AreNotSupported()
	{
		var canvas = new YuvImage(8, 8, true, 8, 8);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			canvas.Blit(new YuvImage(4, 4, false, 8, 8), 0, 0));
		Assert.ThrowsExactly<NotSupportedException>(() =>
			canvas.Blit(new YuvImage(4, 4, true, 8, 8), 1, 0));
	}

	private static HevcPicture Picture(string name)
	{
		var stream = HevcReconstructionStreams.All.First(s => s.Name == name).Stream();
		var nals = SyntheticHevc.SplitAnnexB(stream);
		return HevcPicture.Parse(new HevcConfig(1, 0, 1, 8, 8, 4, []), SyntheticHevc.LengthPrefixed(nals));
	}

	[TestMethod]
	public void FromFrame_Monochrome_HasNoChromaPlanes()
	{
		var picture = Picture("R8Gray");
		var image = YuvImage.FromFrame(HevcFrameDecoder.Decode(picture), picture.Sps);

		Assert.IsFalse(image.HasChroma);
		Assert.IsNull(image.Cb);
		Assert.AreEqual(picture.Sps.OutputWidth, image.Width);
	}

	[TestMethod]
	public void FromFrame_Colour_HasThreePlanes()
	{
		var picture = Picture("R1Ctb64");
		var image = YuvImage.FromFrame(HevcFrameDecoder.Decode(picture), picture.Sps);

		Assert.IsTrue(image.HasChroma);
		Assert.HasCount(image.ChromaWidth * image.ChromaHeight, image.Cb!);
	}

	[TestMethod]
	[DataRow(1, 1080, 0.2126, 0.0722)]
	[DataRow(4, 480, 0.30, 0.11)]
	[DataRow(5, 480, 0.299, 0.114)]
	[DataRow(6, 480, 0.299, 0.114)]
	[DataRow(7, 480, 0.212, 0.087)]
	[DataRow(9, 2160, 0.2627, 0.0593)]
	[DataRow(10, 2160, 0.2627, 0.0593)]
	[DataRow(2, 720, 0.2126, 0.0722)] // unspecified: HD
	[DataRow(2, 719, 0.299, 0.114)] // unspecified: SD
	public void Coefficients_FollowTheMatrixCoefficients(int matrix, int height, double kr, double kb)
	{
		Assert.AreEqual((kr, kb), ColourConverter.Coefficients(matrix, height));
	}

	[TestMethod]
	public void Coefficients_UnsupportedMatrix_IsNotSupported()
	{
		Assert.ThrowsExactly<NotSupportedException>(() => ColourConverter.Coefficients(0, 100));
	}
}
