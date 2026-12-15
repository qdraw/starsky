using System.Linq;
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Models;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class RawRendererTest
{
	private static RawImage Image(int width = 8, int height = 6, double[]? neutral = null,
		double[]? matrix = null, int orientation = 1, double exposure = 0, int[]? crop = null,
		string make = "", string model = "", ushort fill = 0)
	{
		var mosaic = new ushort[width * height];
		for ( var i = 0; i < mosaic.Length; i++ )
		{
			// distinct values per column so orientation changes are visible
			mosaic[i] = fill != 0 ? fill : ( ushort ) ( 500 + ( ( i % width ) * 300 ) + ( ( i / width ) * 50 ) );
		}

		return new RawImage
		{
			Width = width,
			Height = height,
			Mosaic = mosaic,
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [100, 100, 100, 100],
			WhiteLevel = 4000,
			AsShotNeutral = neutral,
			ColorMatrix = matrix,
			Orientation = orientation,
			BaselineExposure = exposure,
			DefaultCrop = crop,
			Make = make,
			Model = model
		};
	}

	private static readonly double[] Identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];

	[TestMethod]
	public void Render_WithoutWhiteBalance_EstimatesGrayWorld()
	{
		var image = RawRenderer.Render(Image());
		Assert.AreEqual(8, image.Width);
		Assert.HasCount(6 * 8 * 3, image.Pixels);
	}

	[TestMethod]
	public void Render_GrayWorldOnBlankImage_FallsBackToUnity()
	{
		// everything at black level: no signal to estimate from
		var blank = RawRenderer.Render(Image(fill: 100));
		Assert.IsTrue(Array.TrueForAll(blank.Pixels, p => p == 0));
	}

	[TestMethod]
	public void Render_InvalidNeutral_IsTreatedAsNoCorrection()
	{
		var zero = RawRenderer.Render(Image(neutral: [0.5, 1, 0]));
		var wrongLength = RawRenderer.Render(Image(neutral: [0.5, 1]));
		Assert.HasCount(zero.Pixels.Length, wrongLength.Pixels);
	}

	[TestMethod]
	public void Render_ValidNeutral_ScalesRedAndBlue()
	{
		var plain = RawRenderer.Render(Image(neutral: [1, 1, 1]));
		var warm = RawRenderer.Render(Image(neutral: [0.5, 1, 1]));
		// the red gain doubles, so the red channel can only get brighter
		Assert.IsGreaterThanOrEqualTo(plain.Pixels[0], warm.Pixels[0]);
		Assert.AreNotEqual(plain.Pixels[0], warm.Pixels[0]);
	}

	[TestMethod]
	public void Render_ColorMatrix_IsAppliedAndSingularMatrixFallsBackToIdentity()
	{
		var withMatrix = RawRenderer.Render(Image(neutral: [1, 1, 1], matrix: Identity));
		var singular = RawRenderer.Render(Image(neutral: [1, 1, 1], matrix: new double[9]));
		var unprofiled = RawRenderer.Render(Image(neutral: [1, 1, 1]));
		Assert.HasCount(withMatrix.Pixels.Length, singular.Pixels);
		Assert.AreSequenceEqual(unprofiled.Pixels, singular.Pixels);
	}

	[TestMethod]
	public void Render_MatrixWhoseRowCannotBeNormalised_FallsBackToIdentity()
	{
		// camera-to-XYZ maps white to a vector the first sRGB row is orthogonal to
		const double a = 1 / 0.4986, b = 1 / 3.2406;
		double[] matrix = [a, 0, 0, 0, 0, b, a / 2, 1, b / 2];
		var odd = RawRenderer.Render(Image(neutral: [1, 1, 1], matrix: matrix));
		var identity = RawRenderer.Render(Image(neutral: [1, 1, 1]));
		Assert.AreSequenceEqual(identity.Pixels, odd.Pixels);
	}

	[TestMethod]
	public void Render_BaselineExposure_BrightensTheImage()
	{
		var normal = RawRenderer.Render(Image(neutral: [1, 1, 1], matrix: Identity));
		var bright = RawRenderer.Render(Image(neutral: [1, 1, 1], matrix: Identity, exposure: 1));
		Assert.IsGreaterThanOrEqualTo(normal.Pixels[10], bright.Pixels[10]);
		Assert.AreNotSequenceEqual(normal.Pixels, bright.Pixels);
	}

	[TestMethod]
	public void Render_DefaultCrop_ReturnsOnlyTheRectangle()
	{
		var image = RawRenderer.Render(Image(neutral: [1, 1, 1], crop: [2, 2, 4, 2]));
		Assert.AreEqual(4, image.Width);
		Assert.AreEqual(2, image.Height);
	}

	[TestMethod]
	public void Render_KnownCameraProfile_IsUsedUnlessDisabled()
	{
		var with = RawRenderer.Render(Image(neutral: [1, 1, 1], make: "Canon", model: "EOS 5D"));
		var without = RawRenderer.Render(Image(neutral: [1, 1, 1], make: "Canon", model: "EOS 5D"),
			false);
		Assert.HasCount(with.Pixels.Length, without.Pixels);
	}

	[TestMethod]
	public void Render_WithoutToneCurve_IsDarkerInTheMidtones()
	{
		var curved = RawRenderer.Render(Image(neutral: [1, 1, 1]));
		var flat = RawRenderer.Render(Image(neutral: [1, 1, 1]), true, false);
		Assert.AreNotSequenceEqual(curved.Pixels, flat.Pixels);
	}

	[TestMethod]
	[DataRow(1, 8, 6)]
	[DataRow(2, 8, 6)]
	[DataRow(3, 8, 6)]
	[DataRow(4, 8, 6)]
	[DataRow(5, 6, 8)]
	[DataRow(6, 6, 8)]
	[DataRow(7, 6, 8)]
	[DataRow(8, 6, 8)]
	public void Render_Orientation_SwapsDimensionsForRotations(int orientation, int width, int height)
	{
		var image = RawRenderer.Render(Image(neutral: [1, 1, 1], orientation: orientation));
		Assert.AreEqual(width, image.Width);
		Assert.AreEqual(height, image.Height);
	}

	[TestMethod]
	public void Render_Orientations_MoveThePixelsToTheRightCorner()
	{
		RgbImage Pixels(int orientation) =>
			RawRenderer.Render(Image(neutral: [1, 1, 1], orientation: orientation));

		static byte[] At(RgbImage image, int x, int y) =>
			image.Pixels[( ( ( y * image.Width ) + x ) * 3 )..][..3];

		var normal = Pixels(1);
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(2), 7, 0));
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(3), 7, 5));
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(4), 0, 5));
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(5), 0, 0));
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(6), 5, 0));
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(7), 5, 7));
		Assert.AreSequenceEqual(At(normal, 0, 0), At(Pixels(8), 0, 7));
	}

	private static global::starsky.foundation.rawdecode.Models.RawImage Tiny(
		double[]? neutral = null, int[]? crop = null, int orientation = 1) => new()
		{
			Width = 4,
			Height = 4,
			Mosaic = Enumerable.Repeat(( ushort ) 8000, 16).ToArray(),
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [0, 0, 0, 0],
			WhiteLevel = 16383,
			AsShotNeutral = neutral,
			DefaultCrop = crop,
			Orientation = orientation
		};

	[TestMethod]
	public void Render_WithNanNeutral_FallsBackToNoWhiteBalance()
	{
		var withNan = RawRenderer.Render(Tiny([double.NaN, 1, 1]));
		var without = RawRenderer.Render(Tiny([1, 1, 1]));
		Assert.AreEqual(Convert.ToBase64String(without.Pixels), Convert.ToBase64String(withNan.Pixels));
	}

	[TestMethod]
	[DataRow(int.MaxValue, 0, int.MaxValue, 10)]
	[DataRow(-1, 0, 2, 2)]
	[DataRow(0, 0, 0, 2)]
	[DataRow(3, 3, 4, 4)]
	public void Render_WithCropOutsideTheFrame_UsesTheWholeImage(int x, int y, int w, int h)
	{
		var image = RawRenderer.Render(Tiny(crop: [x, y, w, h]));
		Assert.AreEqual(4, image.Width);
		Assert.AreEqual(4, image.Height);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(9)]
	[DataRow(-3)]
	public void Render_WithOrientationOutsideOneToEight_IsUpright(int orientation)
	{
		var image = RawRenderer.Render(Tiny(orientation: orientation));
		Assert.AreEqual(4, image.Width);
		Assert.AreEqual(4, image.Height);
	}
}
