using System;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HevcReconstructionTest
{
	internal static HevcPicture PictureOf(byte[] annexB)
	{
		var nals = SyntheticHevc.SplitAnnexB(annexB);
		return HevcPicture.Parse(new HevcConfig(1, 0, 1, 8, 8, 4, []), SyntheticHevc.LengthPrefixed(nals));
	}

	/// <summary>Cropped planes as ffmpeg writes them: 8 bit bytes or 16 bit little endian</summary>
	internal static string Md5Of(FramePlanes frame, Sps sps)
	{
		var bytes = new System.Collections.Generic.List<byte>();
		for ( var c = 0; c < frame.Planes.Length; c++ )
		{
			var wide = ( c == 0 ? frame.BitDepthLuma : frame.BitDepthChroma ) > 8;
			var sw = c == 0 ? 1 : sps.SubWidthC;
			var sh = c == 0 ? 1 : sps.SubHeightC;
			for ( var y = sps.CropTop / sh; y < ( sps.Height - sps.CropBottom ) / sh; y++ )
			{
				for ( var x = sps.CropLeft / sw; x < ( sps.Width - sps.CropRight ) / sw; x++ )
				{
					var v = frame.Planes[c][( y * frame.Widths[c] ) + x];
					bytes.Add(( byte ) v);
					if ( wide )
					{
						bytes.Add(( byte ) ( v >> 8 ));
					}
				}
			}
		}

		return Convert.ToHexStringLower(MD5.HashData(bytes.ToArray()));
	}

	[TestMethod]
	public void UnfilteredPictures_MatchFfmpegBitExact()
	{
		foreach ( var (name, md5, stream) in HevcReconstructionStreams.All )
		{
			var picture = PictureOf(stream());
			var frame = HevcFrameDecoder.DecodeUnfiltered(picture);
			Assert.AreEqual(md5, Md5Of(frame, picture.Sps), name);
		}
	}

	[TestMethod]
	public void Streams_ExerciseTheToolsTheyAreNamedAfter()
	{
		bool Any(string name, Func<CuSyntax, TuSyntax, bool> predicate)
		{
			var picture = PictureOf(HevcReconstructionStreams.All.First(s => s.Name == name).Stream());
			var found = false;
			PictureSyntaxParser.Parse(picture,
				ctu => found |= ctu.Cus.Any(cu => cu.Tus.Any(tu => predicate(cu, tu))));
			return found;
		}

		Assert.IsTrue(Any("R4ScalingListTransformSkip", (_, tu) => tu.Luma?.TransformSkip == true));
		Assert.IsTrue(Any("R5QpDeltaChromaOffsets", (cu, _) => cu.CuQpDeltaVal != 0));
		Assert.IsTrue(Any("R9LosslessBypass", (cu, _) => cu.TransquantBypass));
		Assert.IsTrue(Any("R3Ctb16Qp12", (cu, _) => cu.PartNxN));
	}

	[TestMethod]
	public void InverseTransform_DcOnlyIsFlat()
	{
		var coefficients = new int[64];
		coefficients[0] = 64;
		var residual = new int[64];
		InverseTransform.Apply(coefficients, 3, false, false, 8, residual, new int[64]);
		Assert.IsTrue(residual.All(r => r == residual[0]));
		Assert.AreEqual(1, residual[0]); // ((64*64+64)>>7)=32, then (64*32+2048)>>12
	}

	[TestMethod]
	public void IntraPredictor_DcOfFlatReferencesIsFlat()
	{
		var refs = Enumerable.Repeat(100, 129).ToArray();
		var plane = new ushort[16 * 16];
		IntraPredictor.Predict(refs, 3, 1, 0, 8, plane, 16, 0, 0);
		for ( var y = 0; y < 8; y++ )
		{
			for ( var x = 0; x < 8; x++ )
			{
				Assert.AreEqual(100, plane[( y * 16 ) + x]);
			}
		}
	}

	/// <summary>
	///     The files have loop filters on, so the samples cannot be compared before milestone 5;
	///     this checks that scaling lists, QP derivation and prediction run without errors.
	/// </summary>
	[TestMethod]
	public void RealFiles_ReconstructWithoutErrors()
	{
		var folder = Environment.GetEnvironmentVariable("STARSKY_HEIC_SAMPLES");
		if ( string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder) )
		{
			Assert.Inconclusive("STARSKY_HEIC_SAMPLES is not set");
			return;
		}

		foreach ( var file in System.IO.Directory.EnumerateFiles(folder)
			         .Where(f => f.EndsWith(".heic", StringComparison.OrdinalIgnoreCase)) )
		{
			var container = HeifContainer.Parse(System.IO.File.ReadAllBytes(file));
			var node = container.ResolveImage(container.PrimaryItemId!.Value);
			var tiles = node is GridImageNode grid ? grid.Tiles.OfType<CodedImageNode>().ToList() : [( CodedImageNode ) node];
			foreach ( var tile in tiles.Take(4) )
			{
				var picture = HevcPicture.Parse(tile);
				var frame = HevcFrameDecoder.DecodeUnfiltered(picture);
				Assert.IsGreaterThan(0, frame.Planes[0].Max(v => ( int ) v), file);
			}
		}
	}
}
