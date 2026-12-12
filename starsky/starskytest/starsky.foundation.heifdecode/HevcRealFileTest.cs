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
	///     Real phone files: set STARSKY_HEIC_SAMPLES to a folder with .heic files (they are not in
	///     the repository because of their size and private content). Every coded image of the file
	///     (tiles, thumbnail, auxiliary images) must get through parameter set and slice header parsing.
	/// </summary>
	[TestMethod]
	public void RealFiles_AllCodedImagesParse()
	{
		var folder = Environment.GetEnvironmentVariable("STARSKY_HEIC_SAMPLES");
		if ( string.IsNullOrEmpty(folder) || !Directory.Exists(folder) )
		{
			Assert.Inconclusive("STARSKY_HEIC_SAMPLES is not set");
			return;
		}

		var files = Directory.EnumerateFiles(folder, "*.*", SearchOption.TopDirectoryOnly)
			.Where(f => f.EndsWith(".heic", StringComparison.OrdinalIgnoreCase)).ToList();
		Assert.IsNotEmpty(files);
		foreach ( var file in files )
		{
			var container = HeifContainer.Parse(File.ReadAllBytes(file));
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
