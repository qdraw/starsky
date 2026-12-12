using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.rawdecode;
using starsky.foundation.rawdecode.Models;
using starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class RawDecoderTest
{
	private static readonly int[] ExpectedCrop = [2, 1, 4, 3];

	private const int Width = 8;
	private const int Height = 6;

	private static ushort[] Gradient(int max)
	{
		var samples = new ushort[Width * Height];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( ( i * 977 ) % max );
		}

		return samples;
	}

	[TestMethod]
	public void Decode_Uncompressed16_RoundTrips()
	{
		var samples = Gradient(65535);
		var raw = RawDecoder.Decode(SyntheticDng.Uncompressed16(samples, Width, Height));
		Assert.AreEqual(Width, raw.Width);
		Assert.AreEqual(Height, raw.Height);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 }, raw.CfaPattern);
	}

	[TestMethod]
	public void Decode_Uncompressed12Packed_RoundTrips()
	{
		var samples = Gradient(4096);
		var raw = RawDecoder.Decode(SyntheticDng.Uncompressed12(samples, Width, Height));
		Assert.AreSequenceEqual(samples, raw.Mosaic);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(5)]
	public void Decode_LosslessJpeg_RoundTrips(int restartInterval)
	{
		var samples = Gradient(4096);
		var jpeg = SyntheticDng.LosslessJpeg(samples, Width, Height, 12, false, restartInterval);
		var dng = SyntheticDng.Create(samples, Width, Height, 12, 7, jpeg, 4095);
		var raw = RawDecoder.Decode(dng);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
	}

	[TestMethod]
	public void Render_ReturnsFullSizeRgb()
	{
		var raw = RawDecoder.Decode(SyntheticDng.Uncompressed16(Gradient(65535), Width, Height));
		var rgb = RawRenderer.Render(raw);
		Assert.AreEqual(Width, rgb.Width);
		Assert.AreEqual(Height, rgb.Height);
		Assert.HasCount(Width * Height * 3, rgb.Pixels);
	}

	[TestMethod]
	public void Render_UniformGrey_StaysNeutral()
	{
		var samples = new ushort[Width * Height];
		Array.Fill(samples, ( ushort ) 30000);
		var raw = RawDecoder.Decode(SyntheticDng.Uncompressed16(samples, Width, Height));
		var rgb = RawRenderer.Render(raw);
		Assert.AreEqual(rgb.Pixels[0], rgb.Pixels[1]);
		Assert.AreEqual(rgb.Pixels[1], rgb.Pixels[2]);
	}

	[TestMethod]
	public void Decode_TruncatedLosslessJpeg_Throws()
	{
		var samples = Gradient(4096);
		var jpeg = SyntheticDng.LosslessJpeg(samples, Width, Height, 12, false);
		var cut = jpeg.AsSpan(0, jpeg.Length / 2).ToArray();
		var dng = SyntheticDng.Create(samples, Width, Height, 12, 7, cut, 4095);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(dng));
	}

	[TestMethod]
	public void Decode_TruncatedUncompressed_Throws()
	{
		var dng = SyntheticDng.Uncompressed16(Gradient(65535), Width, Height);
		var cut = dng.AsSpan(0, dng.Length - 10).ToArray();
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(cut));
	}

	[TestMethod]
	public void Decode_Garbage_ThrowsNotSupported()
	{
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(new byte[64]));
	}

	[TestMethod]
	public void Decode_UnknownCompression_ThrowsNotSupported()
	{
		var dng = SyntheticDng.Create(new ushort[Width * Height], Width, Height, 16, 99,
			new byte[Width * Height * 2], 65535);
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(dng));
	}

	[TestMethod]
	public void Decode_ReadsOrientationAndDefaultCrop()
	{
		var samples = Gradient(65535);
		var bytes = new byte[samples.Length * 2];
		Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
		var dng = SyntheticDng.Create(samples, Width, Height, 16, 1, bytes, 65535,
		[
			( 274, 3, 1, 6 ),
			( 50719, 3, 2, 2 | ( 1 << 16 ) ), // origin x=2, y=1
			( 50720, 3, 2, 4 | ( 3 << 16 ) ) // size 4x3
		]);
		var raw = RawDecoder.Decode(dng);
		Assert.AreEqual(6, raw.Orientation);
		Assert.IsNotNull(raw.DefaultCrop);
		Assert.AreSequenceEqual(ExpectedCrop, raw.DefaultCrop);

		// crop 4x3 then rotate 90 degrees: 3x4
		var rgb = RawRenderer.Render(raw);
		Assert.AreEqual(3, rgb.Width);
		Assert.AreEqual(4, rgb.Height);
	}

	[TestMethod]
	public void Render_Orientation6_RotatesClockwise()
	{
		// 2x2 mosaic is all green except the top-left red cell; flat colours make a corner test possible
		var mosaic = new ushort[] { 60000, 0, 0, 0 };
		var raw = new RawImage
		{
			Width = 2,
			Height = 2,
			Mosaic = mosaic,
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [0, 0, 0, 0],
			WhiteLevel = 65535,
			Orientation = 6
		};
		var upright = RawRenderer.Render(new RawImage
		{
			Width = 2,
			Height = 2,
			Mosaic = mosaic,
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [0, 0, 0, 0],
			WhiteLevel = 65535
		});
		var rotated = RawRenderer.Render(raw);
		// top-left of the source ends up top-right after a 90 degree clockwise rotation
		Assert.AreEqual(upright.Pixels[0], rotated.Pixels[3]);
		Assert.AreEqual(upright.Pixels[1], rotated.Pixels[4]);
		Assert.AreEqual(upright.Pixels[2], rotated.Pixels[5]);
	}

	[TestMethod]
	public void Render_BaselineExposure_BrightensOutput()
	{
		var mosaic = new ushort[Width * Height];
		Array.Fill(mosaic, ( ushort ) 8000);
		RawImage Make(double stops) => new()
		{
			Width = Width,
			Height = Height,
			Mosaic = mosaic,
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [0, 0, 0, 0],
			WhiteLevel = 65535,
			BaselineExposure = stops
		};
		var flat = RawRenderer.Render(Make(0));
		var bright = RawRenderer.Render(Make(1));
		Assert.IsGreaterThan(flat.Pixels[1], bright.Pixels[1]);
	}
}
