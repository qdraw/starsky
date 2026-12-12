using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcSyntaxParseTest
{
	private static HevcPicture PictureOf(byte[] annexB)
	{
		var nals = SyntheticHevc.SplitAnnexB(annexB);
		var config = new HevcConfig(1, 0, 1, 8, 8, 4, []);
		return HevcPicture.Parse(config, SyntheticHevc.LengthPrefixed(nals));
	}

	private static List<CtuSyntax> Parse(HevcPicture picture)
	{
		var ctus = new List<CtuSyntax>();
		PictureSyntaxParser.Parse(picture, ctus.Add);
		return ctus;
	}

	[TestMethod]
	[DataRow("A8BitWpp")]
	[DataRow("B10BitCrop")]
	[DataRow("CGray")]
	[DataRow("DScalingList")]
	[DataRow("EVui")]
	public void X265Streams_ParseToExactEnd(string name)
	{
		var stream = name switch
		{
			"A8BitWpp" => HevcTestStreams.A8BitWpp,
			"B10BitCrop" => HevcTestStreams.B10BitCrop,
			"CGray" => HevcTestStreams.CGray,
			"DScalingList" => HevcTestStreams.DScalingList,
			_ => HevcTestStreams.EVui
		};
		var picture = PictureOf(stream);
		var ctus = Parse(picture);
		Assert.HasCount(picture.Sps.PicSizeInCtbs, ctus);
		AssertSane(picture, ctus);
	}

	[TestMethod]
	public void X265ToolsStream_ParsesOrIsRejectedCleanly()
	{
		var picture = PictureOf(HevcTestStreams.FTools);
		try
		{
			AssertSane(picture, Parse(picture));
		}
		catch ( NotSupportedException )
		{
			// transform_skip_context and friends are intentionally not implemented
		}
	}

	private static void AssertSane(HevcPicture picture, List<CtuSyntax> ctus)
	{
		long area = 0;
		foreach ( var cu in ctus.SelectMany(c => c.Cus) )
		{
			area += 1L << ( cu.Log2Size * 2 );
			Assert.IsTrue(cu.IntraLumaModes.All(m => m is >= 0 and <= 34));
			if ( picture.Sps.ChromaArrayType != 0 )
			{
				Assert.IsTrue(cu.IntraChromaMode is >= 0 and <= 34);
			}
		}

		Assert.IsGreaterThanOrEqualTo(picture.Sps.Width * picture.Sps.Height, area);
	}

	[TestMethod]
	public void TruncatedSliceData_Throws()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var segment = picture.Slices[0];
		var cut = segment.Rbsp.Data.Take(segment.Header.DataOffset + 40).ToArray();
		var broken = new HevcPicture
		{
			Sps = picture.Sps,
			Pps = picture.Pps,
			Slices = [new SliceSegment(segment.Header, new Rbsp(cut, segment.Rbsp.RemovedPositions))]
		};
		Assert.ThrowsExactly<InvalidDataException>(() => Parse(broken));
	}

	[TestMethod]
	public void RealFiles_AllCodedImagesParseToExactEnd()
	{
		var folder = Environment.GetEnvironmentVariable("STARSKY_HEIC_SAMPLES");
		if ( string.IsNullOrEmpty(folder) || !Directory.Exists(folder) )
		{
			Assert.Inconclusive("STARSKY_HEIC_SAMPLES is not set");
			return;
		}

		foreach ( var file in HeicSamples.Supported(folder) )
		{
			var container = HeifContainer.Parse(File.ReadAllBytes(file));
			var ids = new List<uint> { container.PrimaryItemId!.Value };
			ids.AddRange(container.GetThumbnailIds(ids[0]));
			ids.AddRange(container.GetAuxiliaryImages(ids[0]).Select(a => a.Id));
			foreach ( var coded in ids.SelectMany(id => CodedImages(container.ResolveImage(id))) )
			{
				var picture = HevcPicture.Parse(coded);
				var ctus = Parse(picture);
				Assert.HasCount(picture.Sps.PicSizeInCtbs, ctus, file);
			}
		}
	}

	private static IEnumerable<CodedImageNode> CodedImages(HeifImageNode node)
	{
		return node switch
		{
			CodedImageNode coded => [coded],
			GridImageNode grid => grid.Tiles.SelectMany(CodedImages),
			OverlayImageNode overlay => overlay.Layers.SelectMany(l => CodedImages(l.Image)),
			_ => []
		};
	}

	[TestMethod]
	public void SlicesThatDoNotCoverThePicture_Throw()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var empty = new HevcPicture { Sps = picture.Sps, Pps = picture.Pps, Slices = [] };
		Assert.ThrowsExactly<InvalidDataException>(() => Parse(empty));
	}
}
