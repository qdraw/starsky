using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcRealFileTest
{
	/// <summary>
	///     Every coded image of the sample (tiles, thumbnail, auxiliary images) must get through
	///     parameter set and slice header parsing.
	/// </summary>
	[TestMethod]
	public void Samples_AllCodedImagesParse()
	{
		foreach ( var (file, bytes) in HeicSamples.All() )
		{
			var container = HeifContainer.Parse(bytes);
			var ids = new List<uint> { container.PrimaryItemId!.Value };
			ids.AddRange(container.GetThumbnailIds(ids[0]));
			ids.AddRange(container.GetAuxiliaryImages(ids[0]).Select(a => a.Id));

			var pictures = 0;
			foreach ( var id in ids )
			{
				foreach ( var coded in CodedImages(container.ResolveImage(id)) )
				{
					var picture = HevcPicture.Parse(coded);
					pictures++;
					Assert.AreEqual(coded.Width, picture.Sps.OutputWidth, file);
					Assert.AreEqual(coded.Height, picture.Sps.OutputHeight, file);
					Assert.AreEqual(coded.Config.BitDepthLuma, picture.Sps.BitDepthLuma, file);
					Assert.AreEqual(coded.Config.ChromaFormat, picture.Sps.ChromaFormatIdc, file);
					Assert.IsTrue(picture.Slices.All(s => s.Header.SliceType == SliceType.I), file);
					Assert.IsGreaterThan(0, picture.Slices[0].Data.Length, file);
				}
			}

			Assert.IsGreaterThan(0, pictures, file);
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
}
