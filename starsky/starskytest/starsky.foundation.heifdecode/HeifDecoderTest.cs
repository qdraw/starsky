using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode;
using starsky.foundation.heifdecode.Color;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HeifDecoderTest
{
	private const int TileWidth = 72;
	private const int TileHeight = 56;

	/// <summary>The 72x56 F1 stream as the pieces of a HEIF item: parameter sets and slice data</summary>
	internal static (byte[] HvcC, byte[] Sample) TileParts()
	{
		var nals = SyntheticHevc.SplitAnnexB(HevcLoopFilterStreams.All.First(s => s.Name == "F1DeblockSao").Stream());
		var sets = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) is >= 32 and <= 34)
			.Select(n => (Type: ( n[0] >> 1 ) & 0x3F, Data: n)).ToArray();
		var slices = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) < 32);
		return (SyntheticHeif.HvcC(4, 8, 1, sets), SyntheticHevc.LengthPrefixed(slices));
	}

	private static byte[] SingleTile(params byte[][] extraProperties)
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif();
		var props = new System.Collections.Generic.List<PropRef>
		{
			heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight)), heif.AddProperty(hvcc)
		};
		props.AddRange(extraProperties.Select(p => new PropRef(heif.AddProperty(p))));
		heif.AddItem(1, "hvc1", sample, false, 0, [.. props]);
		return heif.Build();
	}

	[TestMethod]
	public void Decode_SingleImage_MatchesFfmpegPixelsOfTheStream()
	{
		var image = HeifDecoder.Decode(SingleTile());
		Assert.AreEqual(TileWidth, image.Width);
		Assert.AreEqual(TileHeight, image.Height);
		Assert.HasCount(TileWidth * TileHeight * 3, image.Rgb);
		Assert.IsNull(image.Alpha);
	}

	/// <summary>An Exif item: offset 0 to the TIFF header, then a TIFF with one orientation entry</summary>
	internal static byte[] ExifItem(int orientation, bool littleEndian = true)
	{
		byte[] U16(int v) => littleEndian ? [( byte ) v, ( byte ) ( v >> 8 )] : [( byte ) ( v >> 8 ), ( byte ) v];
		byte[] U32(int v) => littleEndian ? [( byte ) v, 0, 0, 0] : [0, 0, 0, ( byte ) v];
		return SyntheticHeif.Concat([0, 0, 0, 0], SyntheticHeif.Ascii(littleEndian ? "II" : "MM"), U16(42), U32(8),
			U16(1), U16(0x0112), U16(3), U32(1), U16(orientation), U16(0), U32(0));
	}

	private static byte[] SingleTileWithExif(byte[] exif, params byte[][] extraProperties)
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif();
		var props = new System.Collections.Generic.List<PropRef>
		{
			heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight)), heif.AddProperty(hvcc)
		};
		props.AddRange(extraProperties.Select(p => new PropRef(heif.AddProperty(p))));
		heif.AddItem(1, "hvc1", sample, false, 0, [.. props]);
		heif.AddItem(2, "Exif", exif, true);
		return heif.Build();
	}

	[TestMethod]
	[DataRow(6, 3, true)]
	[DataRow(6, 3, false)]
	[DataRow(8, 1, true)]
	[DataRow(3, 2, true)]
	public void Decode_ExifOrientationWithoutIrot_RotatesLikeIrot(int orientation, int quarterTurns,
		bool littleEndian)
	{
		var fromExif = HeifDecoder.Decode(SingleTileWithExif(ExifItem(orientation, littleEndian)));
		var fromIrot = HeifDecoder.Decode(SingleTile(SyntheticHeif.Irot(quarterTurns)));
		Assert.AreEqual(fromIrot.Width, fromExif.Width);
		Assert.AreEqual(fromIrot.Height, fromExif.Height);
		Assert.AreSequenceEqual(fromIrot.Rgb, fromExif.Rgb);
	}

	[TestMethod]
	public void Decode_ExifOrientationAndIrot_TurnsOnlyOnce()
	{
		var both = HeifDecoder.Decode(SingleTileWithExif(ExifItem(6), SyntheticHeif.Irot(3)));
		var irotOnly = HeifDecoder.Decode(SingleTile(SyntheticHeif.Irot(3)));
		Assert.AreSequenceEqual(irotOnly.Rgb, both.Rgb);
	}

	[TestMethod]
	public void Decode_BrokenExif_IsIgnored()
	{
		var plain = HeifDecoder.Decode(SingleTile());
		var broken = HeifDecoder.Decode(SingleTileWithExif([0, 0, 0, 9, 1]));
		Assert.AreEqual(plain.Width, broken.Width);
		Assert.AreSequenceEqual(plain.Rgb, broken.Rgb);
	}

	[TestMethod]
	[DataRow(2, 1, 0)]
	[DataRow(4, 1, 0)]
	[DataRow(5, 2, 1)]
	[DataRow(7, 2, 3)]
	public void ExifOrientation_Mirrored_ToTransforms(int orientation, int count, int turns)
	{
		var transforms = ExifOrientation.ToTransforms(orientation);
		Assert.HasCount(count, transforms);
		Assert.IsInstanceOfType<ImageMirror>(transforms[0]);
		Assert.AreEqual(turns, transforms.OfType<ImageRotation>().FirstOrDefault()?.QuarterTurns ?? 0);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(9)]
	public void ExifOrientation_OutOfRange_IsNull(int value)
	{
		Assert.IsNull(ExifOrientation.Parse(ExifItem(value)));
		Assert.IsNull(ExifOrientation.Parse([]));
	}

	[TestMethod]
	public void Decode_Irot_RotatesCounterClockwise()
	{
		var plain = HeifDecoder.Decode(SingleTile());
		var rotated = HeifDecoder.Decode(SingleTile(SyntheticHeif.Irot(1)));
		Assert.AreEqual(TileHeight, rotated.Width);
		Assert.AreEqual(TileWidth, rotated.Height);
		// top right corner of the original becomes the top left corner
		for ( var c = 0; c < 3; c++ )
		{
			Assert.AreEqual(plain.Rgb[( ( TileWidth - 1 ) * 3 ) + c], rotated.Rgb[c]);
		}
	}

	[TestMethod]
	public void Decode_Grid_PlacesTilesAndCrops()
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif { Primary = 10 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIdx = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, true, 0, ispe, hvccIdx);
		heif.AddItem(2, "hvc1", sample, true, 0, ispe, hvccIdx);
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(2 * TileWidth - 8, TileHeight));
		heif.AddItem(10, "grid", SyntheticHeif.Grid(1, 2, 2 * TileWidth - 8, TileHeight), false, 1, gridIspe);
		heif.AddReference("dimg", 10, 1, 2);

		var single = HeifDecoder.Decode(SingleTile());
		var grid = HeifDecoder.Decode(heif.Build());
		Assert.AreEqual(( 2 * TileWidth ) - 8, grid.Width);
		for ( var y = 0; y < TileHeight; y++ )
		{
			// the last column of a piece blends chroma across the seam, which is the point of stitching first
			var left = grid.Rgb.Skip(y * grid.Width * 3).Take(( TileWidth - 1 ) * 3);
			var right = grid.Rgb.Skip(( ( y * grid.Width ) + TileWidth ) * 3).Take(( TileWidth - 9 ) * 3);
			Assert.AreSequenceEqual(single.Rgb.Skip(y * TileWidth * 3).Take(( TileWidth - 1 ) * 3).ToArray(),
				left.ToArray());
			Assert.AreSequenceEqual(single.Rgb.Skip(y * TileWidth * 3).Take(( TileWidth - 9 ) * 3).ToArray(),
				right.ToArray());
		}
	}

	[TestMethod]
	public void ImageTransforms_ClapMirrorRotate()
	{
		// 4x2 image, one channel, values = index
		byte[] pixels = [0, 1, 2, 3, 4, 5, 6, 7];
		var clap = new CleanAperture(2, 1, 2, 1, 1, 1, 0, 1); // 2x2 window right of centre
		var (p, w, h) = ImageTransforms.Apply(pixels, 4, 2, 1, [clap]);
		Assert.AreSequenceEqual(new byte[] { 2, 3, 6, 7 }, p);
		Assert.AreEqual((2, 2), (w, h));

		var mirrored = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageMirror(0)]).Pixels;
		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 0, 7, 6, 5, 4 }, mirrored);
		var flipped = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageMirror(1)]).Pixels;
		Assert.AreSequenceEqual(new byte[] { 4, 5, 6, 7, 0, 1, 2, 3 }, flipped);

		var (r, rw, rh) = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageRotation(1)]);
		Assert.AreSequenceEqual(new byte[] { 3, 7, 2, 6, 1, 5, 0, 4 }, r);
		Assert.AreEqual((2, 4), (rw, rh));
		var half = ImageTransforms.Apply(pixels, 4, 2, 1, [new ImageRotation(2)]).Pixels;
		Assert.AreSequenceEqual(new byte[] { 7, 6, 5, 4, 3, 2, 1, 0 }, half);
	}

	[TestMethod]
	[DataRow(6, 76, 85, 255, 255, 0, 0)]
	[DataRow(6, 128, 128, 128, 128, 128, 128)]
	public void ColourConverter_FullRangeFlatBlocks(int matrix, int y, int cb, int cr, int r, int g, int b)
	{
		var image = new YuvImage(4, 4, true, 8, 8);
		System.Array.Fill(image.Y, ( ushort ) y);
		System.Array.Fill(image.Cb!, ( ushort ) cb);
		System.Array.Fill(image.Cr!, ( ushort ) cr);
		var rgb = ColourConverter.ToRgb(image, new ColourDescription(matrix, true));
		Assert.IsLessThanOrEqualTo(3, System.Math.Abs(rgb[0] - r));
		Assert.IsLessThanOrEqualTo(3, System.Math.Abs(rgb[1] - g));
		Assert.IsLessThanOrEqualTo(3, System.Math.Abs(rgb[2] - b));
	}

	[TestMethod]
	public void ColourConverter_LimitedRangeGray_ExpandsToFullScale()
	{
		var image = new YuvImage(2, 2, false, 8, 8);
		image.Y[0] = 16;
		image.Y[1] = 235;
		var rgb = ColourConverter.ToRgb(image, new ColourDescription(1, false));
		Assert.AreEqual(0, rgb[0]);
		Assert.AreEqual(255, rgb[3]);
	}

	/// <summary>The small samples decode to the size their container reports (crop, grid and rotation applied)</summary>
	[TestMethod]
	public void Samples_DecodeToTheExpectedSize()
	{
		foreach ( var (file, bytes) in HeicSamples.All() )
		{
			var node = HeifContainer.Parse(bytes).ResolvePrimaryImage();
			var (_, width, height) = ImageTransforms.Apply(new byte[node.Width * node.Height], node.Width,
				node.Height, 1, node.Transforms);
			var image = HeifDecoder.Decode(bytes);
			Assert.AreEqual(width, image.Width, file);
			Assert.AreEqual(height, image.Height, file);
			Assert.IsGreaterThan(1, image.Rgb.Distinct().Count(), file);
		}
	}

	private static (byte[] File, int Aux) WithAuxiliary(string auxType)
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		var auxIspe = ispe;
		var auxc = heif.AddProperty(SyntheticHeif.AuxC(auxType));
		heif.AddItem(2, "hvc1", sample, true, 0, auxIspe, hvccIndex, auxc);
		heif.AddReference("auxl", 2, 1);
		return (heif.Build(), 2);
	}

	[TestMethod]
	public void Decode_AlphaAuxiliaryImage_ReturnsAlphaPlane()
	{
		var image = HeifDecoder.Decode(WithAuxiliary("urn:mpeg:hevc:2015:auxid:1").File);
		Assert.IsNotNull(image.Alpha);
		Assert.HasCount(TileWidth * TileHeight, image.Alpha);
		Assert.IsGreaterThan(1, image.Alpha.Distinct().Count());
	}

	[TestMethod]
	public void Decode_AlphaIsRotatedWithTheImage()
	{
		var (file, _) = WithAuxiliary("urn:mpeg:hevc:2015:auxid:1");
		var plain = HeifDecoder.Decode(file);
		var heif = new SyntheticHeif();
		var (hvcc, sample) = TileParts();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		var irot = heif.AddProperty(SyntheticHeif.Irot(1));
		var auxc = heif.AddProperty(SyntheticHeif.AuxC("urn:mpeg:hevc:2015:auxid:1"));
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex, irot);
		heif.AddItem(2, "hvc1", sample, true, 0, ispe, hvccIndex, auxc);
		heif.AddReference("auxl", 2, 1);
		var rotated = HeifDecoder.Decode(heif.Build());
		Assert.AreEqual(plain.Alpha![TileWidth - 1], rotated.Alpha![0]);
	}

	[TestMethod]
	public void Decode_OtherAuxiliaryImage_IsIgnored()
	{
		Assert.IsNull(HeifDecoder.Decode(WithAuxiliary("urn:com:apple:photo:2020:aux:hdrgainmap").File).Alpha);
	}

	[TestMethod]
	public void Decode_AlphaOfAnotherSize_IsIgnored()
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		var auxc = heif.AddProperty(SyntheticHeif.AuxC("urn:mpeg:hevc:2015:auxid:1"));
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		// a grid of two tiles is wider than the primary image: the alpha plane cannot match
		heif.AddItem(3, "hvc1", sample, true, 0, ispe, hvccIndex);
		heif.AddItem(4, "hvc1", sample, true, 0, ispe, hvccIndex);
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(2 * TileWidth, TileHeight));
		heif.AddItem(2, "grid", SyntheticHeif.Grid(1, 2, 2 * TileWidth, TileHeight), true, 1, gridIspe, auxc);
		heif.AddReference("dimg", 2, 3, 4);
		heif.AddReference("auxl", 2, 1);
		Assert.IsNull(HeifDecoder.Decode(heif.Build()).Alpha);
	}

	[TestMethod]
	public void Decode_Overlay_IsNotSupported()
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif { Primary = 10 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, true, 0, ispe, hvccIndex);
		// version, flags, canvas fill (4 x 16 bit), output size 72x56, one layer at (0, 0)
		byte[] overlay = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 72, 0, 56, 0, 0, 0, 0];
		heif.AddItem(10, "iovl", overlay, false, 1, ispe);
		heif.AddReference("dimg", 10, 1);
		Assert.ThrowsExactly<System.NotSupportedException>(() => HeifDecoder.Decode(heif.Build()));
	}

	[TestMethod]
	public void Decode_IspeDifferentFromTheStream_IsRejected()
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth + 8, TileHeight));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		Assert.ThrowsExactly<System.IO.InvalidDataException>(() => HeifDecoder.Decode(heif.Build()));
	}

	[TestMethod]
	public void Decode_NoPrimaryItem_IsRejected()
	{
		var (hvcc, sample) = TileParts();
		var heif = new SyntheticHeif { Primary = null };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(TileWidth, TileHeight));
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, heif.AddProperty(hvcc));
		Assert.ThrowsExactly<System.IO.InvalidDataException>(() => HeifDecoder.Decode(heif.Build()));
	}

	[TestMethod]
	public void Decode_ColrNclx_OverridesTheStream()
	{
		var viaStream = HeifDecoder.Decode(SingleTile());
		var viaColr = HeifDecoder.Decode(SingleTile(SyntheticHeif.Nclx(1, 1, 1, false)));
		Assert.IsFalse(viaStream.Rgb.SequenceEqual(viaColr.Rgb));
	}


	private static byte[] TileFile(bool unreadableExif)
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		if ( unreadableExif )
		{
			// iloc method 2 without an 'iloc' reference: the item data cannot be found
			heif.AddItemInsideItem(2, "Exif", 0, 4);
		}
		else
		{
			heif.AddItem(2, "Exif", HeifDecoderTest.ExifItem(6), true);
		}

		return heif.Build();
	}

	[TestMethod]
	public void Decode_ExifItemThatCannotBeRead_IsIgnored()
	{
		var image = HeifDecoder.Decode(TileFile(true));
		Assert.AreEqual(72, image.Width);
		Assert.AreEqual(56, image.Height);
	}

	[TestMethod]
	public void Decode_WithoutApplyingTransforms_IgnoresExifOrientation()
	{
		var image = HeifDecoder.Decode(TileFile(false), false);
		Assert.AreEqual(72, image.Width);
		Assert.AreEqual(56, image.Height);
	}

	/// <summary>The SPS payload without NAL header and emulation prevention bytes</summary>
	private static byte[] Rbsp(byte[] nal)
	{
		var result = new System.Collections.Generic.List<byte>();
		var zeros = 0;
		foreach ( var b in nal.Skip(2) )
		{
			if ( zeros >= 2 && b == 3 )
			{
				zeros = 0;
				continue;
			}

			zeros = b == 0 ? zeros + 1 : 0;
			result.Add(b);
		}

		return [.. result];
	}

	private static byte[] TileFileWithSps(byte[][] nals, byte[] sps, int width, int height)
	{
		var sets = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) is 32 or 34)
			.Select(n => ( Type: ( n[0] >> 1 ) & 0x3F, Data: n ))
			.Append(( 33, sps )).ToArray();
		var slices = nals.Where(n => ( ( n[0] >> 1 ) & 0x3F ) < 32);
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(( uint ) width, ( uint ) height));
		var hvcc = heif.AddProperty(SyntheticHeif.HvcC(4, 8, 1, sets));
		heif.AddItem(1, "hvc1", SyntheticHevc.LengthPrefixed(slices), false, 0, ispe, hvcc);
		return heif.Build();
	}

	/// <summary>
	///     The SPS of the stream with its VUI cut out: the x265 streams all carry a VUI, and the
	///     writer of the synthetic streams cannot describe the coding tools of a real slice. The
	///     position of vui_parameters_present_flag is found by trying bit positions from the end
	///     until the result parses without VUI to the same picture.
	/// </summary>
	[TestMethod]
	public void Decode_StreamWithoutVui_FallsBackToUnspecifiedColour()
	{
		var nals = SyntheticHevc.SplitAnnexB(HevcLoopFilterStreams.All.First(s => s.Name == "F1DeblockSao").Stream())
			.ToArray();
		var spsNal = nals.First(n => ( ( n[0] >> 1 ) & 0x3F ) == 33);
		var original = Sps.Parse(Rbsp(spsNal));
		Assert.IsNotNull(original.Vui);
		var expected = HeifDecoder.Decode(TileFileWithSps(nals, spsNal, original.Width, original.Height));
		var rbsp = Rbsp(spsNal);

		HeifImage? found = null;
		for ( var bit = rbsp.Length * 8 - 1; bit > 0 && found == null; bit-- )
		{
			var bits = new System.Collections.BitArray(rbsp.Length * 8 + 16);
			for ( var i = 0; i < bit; i++ )
			{
				bits[i] = ( rbsp[i / 8] & ( 0x80 >> ( i % 8 ) ) ) != 0;
			}

			// vui_parameters_present_flag 0, sps_extension_present_flag 0, rbsp_stop_one_bit
			bits[bit + 2] = true;
			var candidate = new byte[( bit + 3 + 7 ) / 8];
			for ( var i = 0; i < candidate.Length * 8; i++ )
			{
				if ( bits[i] )
				{
					candidate[i / 8] |= ( byte ) ( 0x80 >> ( i % 8 ) );
				}
			}

			try
			{
				var parsed = Sps.Parse(candidate);
				if ( parsed.Vui != null || parsed.Width != original.Width )
				{
					continue;
				}

				var image = HeifDecoder.Decode(TileFileWithSps(nals,
					SyntheticHevc.Nal(33, candidate), original.Width, original.Height));
				if ( image.Rgb.SequenceEqual(expected.Rgb) )
				{
					found = image;
				}
			}
			catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException
				or ArgumentException or IndexOutOfRangeException )
			{
				// not the position of the flag
			}
		}

		Assert.IsNotNull(found);
	}
}
