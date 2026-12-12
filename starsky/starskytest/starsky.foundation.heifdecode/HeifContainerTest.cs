using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class HeifContainerTest
{
	private static readonly byte[] Vps = [0x40, 0x01, 0x0C, 0x01];
	private static readonly byte[] Sps = [0x42, 0x01, 0x01, 0x01, 0x60];
	private static readonly byte[] Pps = [0x44, 0x01, 0xC1, 0x72];

	private static byte[] HvcCBox(int lengthSize = 4, int bitDepth = 8, int chroma = 1) =>
		SyntheticHeif.HvcC(lengthSize, bitDepth, chroma, (32, Vps), (33, Sps), (34, Pps));

	private static SyntheticHeif SingleImage(out byte[] sample)
	{
		sample = SyntheticHeif.Concat(SyntheticHeif.Nal(19, 10), SyntheticHeif.Nal(1, 4));
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(64, 48));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, new PropRef(hvcc, true));
		return heif;
	}

	[TestMethod]
	public void Parse_SingleCodedImage_ResolvesPrimary()
	{
		var heif = SingleImage(out var sample);
		var container = HeifContainer.Parse(heif.Build());

		Assert.AreEqual("heic", container.MajorBrand);
		Assert.AreEqual("pict", container.HandlerType);
		Assert.AreEqual(1u, container.PrimaryItemId);

		var image = container.ResolvePrimaryImage() as CodedImageNode;
		Assert.IsNotNull(image);
		Assert.AreEqual(64, image.Width);
		Assert.AreEqual(48, image.Height);
		Assert.AreSequenceEqual(sample, image.Data);
		Assert.AreEqual(4, image.Config.NalLengthSize);
		Assert.AreEqual(8, image.Config.BitDepthLuma);
		Assert.AreEqual(1, image.Config.ChromaFormat);
		Assert.HasCount(3, image.Config.ParameterSets);
		Assert.AreEqual(HevcConfig.NalSps, image.Config.ParameterSets[1].Type);
		Assert.AreSequenceEqual(Sps, image.Config.ParameterSets[1].Data);
	}

	[TestMethod]
	public void SplitNalUnits_ReturnsTypesAndData()
	{
		var heif = SingleImage(out _);
		var image = ( CodedImageNode ) HeifContainer.Parse(heif.Build()).ResolvePrimaryImage();
		var nals = image.Config.SplitNalUnits(image.Data);

		Assert.HasCount(2, nals);
		Assert.AreEqual(19, nals[0].Type);
		Assert.HasCount(12, nals[0].Data);
		Assert.AreEqual(1, nals[1].Type);
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(4)]
	public void SplitNalUnits_AnyLengthSize(int lengthSize)
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(16, 16));
		var hvcc = heif.AddProperty(HvcCBox(lengthSize));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19, 7, lengthSize), false, 0, ispe, hvcc);

		var image = ( CodedImageNode ) HeifContainer.Parse(heif.Build()).ResolvePrimaryImage();
		Assert.AreEqual(lengthSize, image.Config.NalLengthSize);
		Assert.HasCount(1, image.Config.SplitNalUnits(image.Data));
	}

	[TestMethod]
	public void SplitNalUnits_LengthPastEnd_Throws()
	{
		var config = new HevcConfig(1, 93, 1, 8, 8, 4, []);
		Assert.ThrowsExactly<InvalidDataException>(() =>
			config.SplitNalUnits([0, 0, 0, 9, 0x26, 1, 0]));
	}

	[TestMethod]
	public void ReadItemData_IdatConstructionMethod()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		var data = SyntheticHeif.Nal(19, 5);
		heif.AddItem(1, "hvc1", data, false, 1, ispe, hvcc);
		heif.AddItem(2, "Exif", [9, 8, 7]);

		var container = HeifContainer.Parse(heif.Build());
		Assert.AreSequenceEqual(data, container.ReadItemData(1));
		Assert.AreSequenceEqual(new byte[] { 9, 8, 7 }, container.ReadItemData(2));
	}

	[TestMethod]
	public void ReadItemData_ItemConstructionMethod_SlicesOtherItem()
	{
		var heif = new SyntheticHeif();
		heif.AddItem(1, "mime", [10, 11, 12, 13, 14, 15]);
		heif.AddItemInsideItem(2, "mime", 2, 3);
		heif.AddReference("iloc", 2, 1);

		var container = HeifContainer.Parse(heif.Build());
		Assert.AreSequenceEqual(new byte[] { 12, 13, 14 }, container.ReadItemData(2));
	}

	[TestMethod]
	public void ReadItemData_ItemConstructionMethod_CycleThrows()
	{
		var heif = new SyntheticHeif();
		heif.AddItemInsideItem(1, "mime", 0, 1);
		heif.AddReference("iloc", 1, 1);

		var container = HeifContainer.Parse(heif.Build());
		Assert.ThrowsExactly<InvalidDataException>(() => container.ReadItemData(1));
	}

	[TestMethod]
	public void ReadItemData_ExtentPastEndOfFile_Throws()
	{
		var heif = new SyntheticHeif();
		heif.AddItemInsideItem(2, "mime", 0, 0);
		var bytes = heif.Build();
		var container = HeifContainer.Parse(bytes);
		// No iloc reference to a base item
		Assert.ThrowsExactly<InvalidDataException>(() => container.ReadItemData(2));
		Assert.ThrowsExactly<InvalidDataException>(() => container.ReadItemData(99));
	}

	[TestMethod]
	public void ResolvePrimaryImage_Grid_TilesInReferenceOrder()
	{
		var heif = new SyntheticHeif { Primary = 10 };
		var tileIspe = heif.AddProperty(SyntheticHeif.Ispe(512, 512));
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(1000, 900));
		var hvcc = heif.AddProperty(HvcCBox());
		var colr = heif.AddProperty(SyntheticHeif.Nclx(1, 13, 6, true));
		var irot = heif.AddProperty(SyntheticHeif.Irot(3));
		for ( uint i = 1; i <= 4; i++ )
		{
			heif.AddItem(i, "hvc1", SyntheticHeif.Nal(19, ( int ) i), true, 0, tileIspe, hvcc);
		}

		heif.AddItem(10, "grid", SyntheticHeif.Grid(2, 2, 1000, 900), false, 1, gridIspe, colr,
			irot);
		heif.AddReference("dimg", 10, 3, 1, 2, 4);

		var node = HeifContainer.Parse(heif.Build()).ResolvePrimaryImage() as GridImageNode;
		Assert.IsNotNull(node);
		Assert.AreEqual(1000, node.Width);
		Assert.AreEqual(900, node.Height);
		Assert.AreEqual(2, node.Rows);
		Assert.AreEqual(2, node.Columns);
		Assert.AreSequenceEqual(new uint[] { 3, 1, 2, 4 }, node.Tiles.Select(t => t.ItemId));
		Assert.AreEqual(512, node.Tiles[0].Width);
		Assert.HasCount(1, node.Transforms);
		Assert.AreEqual(270, ( ( ImageRotation ) node.Transforms[0] ).Degrees);
		Assert.IsTrue(node.Colour!.FullRange);
		Assert.AreEqual<ushort>(6, node.Colour!.Matrix);
		Assert.AreEqual<ushort>(13, node.Colour!.Transfer);
		Assert.AreEqual<ushort>(1, node.Colour!.Primaries);
	}

	[TestMethod]
	public void ResolvePrimaryImage_GridWithWideSize()
	{
		var heif = new SyntheticHeif { Primary = 5 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(70000, 100));
		var tileIspe = heif.AddProperty(SyntheticHeif.Ispe(70000, 100));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), true, 0, tileIspe, hvcc);
		heif.AddItem(5, "grid", SyntheticHeif.Grid(1, 1, 70000, 100, true), false, 1, ispe);
		heif.AddReference("dimg", 5, 1);

		var node = ( GridImageNode ) HeifContainer.Parse(heif.Build()).ResolvePrimaryImage();
		Assert.AreEqual(70000, node.Width);
	}

	[TestMethod]
	public void ResolvePrimaryImage_GridTileCountMismatch_Throws()
	{
		var heif = new SyntheticHeif { Primary = 5 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(64, 64));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(5, "grid", SyntheticHeif.Grid(2, 2, 128, 128), false, 1, ispe);
		heif.AddReference("dimg", 5, 1);

		var container = HeifContainer.Parse(heif.Build());
		Assert.ThrowsExactly<InvalidDataException>(() => container.ResolvePrimaryImage());
	}

	[TestMethod]
	public void ResolvePrimaryImage_TransformsKeepFileOrder()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(100, 80));
		var hvcc = heif.AddProperty(HvcCBox());
		var clap = heif.AddProperty(SyntheticHeif.Clap(90, 1, 70, 1, 0, 1, 0, 1));
		var irot = heif.AddProperty(SyntheticHeif.Irot(1));
		var imir = heif.AddProperty(SyntheticHeif.Imir(0));
		var pixi = heif.AddProperty(SyntheticHeif.Pixi(8, 8, 8));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc, imir, clap, pixi, irot);

		var node = HeifContainer.Parse(heif.Build()).ResolvePrimaryImage();
		Assert.HasCount(3, node.Transforms);
		Assert.IsInstanceOfType<ImageMirror>(node.Transforms[0]);
		Assert.IsInstanceOfType<CleanAperture>(node.Transforms[1]);
		Assert.IsInstanceOfType<ImageRotation>(node.Transforms[2]);
		Assert.AreEqual(90u, ( ( CleanAperture ) node.Transforms[1] ).WidthNumerator);
		Assert.AreEqual(0, ( ( ImageMirror ) node.Transforms[0] ).Axis);
	}

	[TestMethod]
	public void ResolvePrimaryImage_EssentialUnknownProperty_NotSupported()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		var odd = heif.AddProperty(SyntheticHeif.Unknown("zzzz"));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc, new PropRef(odd, true));

		var container = HeifContainer.Parse(heif.Build());
		Assert.ThrowsExactly<NotSupportedException>(() => container.ResolvePrimaryImage());
	}

	[TestMethod]
	public void ResolvePrimaryImage_NonEssentialUnknownProperty_Ignored()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		var odd = heif.AddProperty(SyntheticHeif.Unknown("zzzz"));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc, odd);

		Assert.IsNotNull(HeifContainer.Parse(heif.Build()).ResolvePrimaryImage());
	}

	[TestMethod]
	public void ResolvePrimaryImage_UnsupportedItemType_NotSupported()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		heif.AddItem(1, "av01", [1, 2, 3], false, 0, ispe);

		var container = HeifContainer.Parse(heif.Build());
		Assert.ThrowsExactly<NotSupportedException>(() => container.ResolvePrimaryImage());
	}

	[TestMethod]
	public void ResolvePrimaryImage_NoPitm_UsesFirstVisibleImage()
	{
		var heif = new SyntheticHeif { Primary = null };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(2, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc);

		Assert.AreEqual(2u, HeifContainer.Parse(heif.Build()).ResolvePrimaryImage().ItemId);
	}

	[TestMethod]
	public void ResolveImage_MissingIspeOrHvcC_Throws()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, hvcc);
		heif.AddItem(2, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe);

		var container = HeifContainer.Parse(heif.Build());
		Assert.ThrowsExactly<InvalidDataException>(() => container.ResolveImage(1));
		Assert.ThrowsExactly<InvalidDataException>(() => container.ResolveImage(2));
	}

	[TestMethod]
	[DataRow(0u, 10u)]
	[DataRow(10u, 0u)]
	[DataRow(100000u, 100000u)]
	public void ResolveImage_ImpossibleSize_Throws(uint width, uint height)
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(width, height));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc);

		var container = HeifContainer.Parse(heif.Build());
		Assert.ThrowsExactly<InvalidDataException>(() => container.ResolveImage(1));
	}

	[TestMethod]
	public void ResolvePrimaryImage_Overlay()
	{
		var heif = new SyntheticHeif { Primary = 9 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(2, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		var overlay = SyntheticHeif.Concat([0, 0], SyntheticHeif.U16(0x1111),
			SyntheticHeif.U16(0x2222), SyntheticHeif.U16(0x3333), SyntheticHeif.U16(0xFFFF),
			SyntheticHeif.U16(20), SyntheticHeif.U16(10),
			SyntheticHeif.U16(0), SyntheticHeif.U16(0), SyntheticHeif.U16(0xFFFC),
			SyntheticHeif.U16(12));
		heif.AddItem(9, "iovl", overlay, false, 1);
		heif.AddReference("dimg", 9, 1, 2);

		var node = HeifContainer.Parse(heif.Build()).ResolvePrimaryImage() as OverlayImageNode;
		Assert.IsNotNull(node);
		Assert.AreEqual(20, node.Width);
		Assert.AreEqual(10, node.Height);
		Assert.AreEqual(0x3333, node.CanvasFill[2]);
		Assert.HasCount(2, node.Layers);
		Assert.AreEqual(-4, node.Layers[1].X);
		Assert.AreEqual(12, node.Layers[1].Y);
	}

	[TestMethod]
	public void ThumbnailsAndAuxiliaryImages_FollowReferences()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox(1, 8, 0));
		var aux = heif.AddProperty(SyntheticHeif.AuxC("urn:mpeg:hevc:2015:auxid:1"));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc);
		heif.AddItem(2, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(3, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc, aux);
		heif.AddReference("thmb", 2, 1);
		heif.AddReference("auxl", 3, 1);

		var container = HeifContainer.Parse(heif.Build());
		Assert.AreSequenceEqual(new uint[] { 2 }, container.GetThumbnailIds(1));
		var auxiliary = container.GetAuxiliaryImages(1);
		Assert.HasCount(1, auxiliary);
		Assert.AreEqual(3u, auxiliary[0].Id);
		Assert.AreEqual("urn:mpeg:hevc:2015:auxid:1", auxiliary[0].AuxType);
		Assert.AreEqual(0, ( ( CodedImageNode ) container.ResolveImage(3) ).Config.ChromaFormat);
	}

	[TestMethod]
	public void Parse_IccColour_KeepsProfile()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		var colr = heif.AddProperty(SyntheticHeif.Box("colr", SyntheticHeif.Ascii("prof"),
			[1, 2, 3, 4]));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc, colr);

		var node = HeifContainer.Parse(heif.Build()).ResolvePrimaryImage();
		Assert.AreEqual("prof", node.Colour?.ColourType);
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 4 }, node.Colour?.IccProfile);
	}

	[TestMethod]
	public void Parse_NotAHeifFile_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse([]));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			HeifContainer.Parse(new byte[64].Select((_, i) => ( byte ) ( i * 7 )).ToArray()));
		// ftyp without meta
		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse(
			SyntheticHeif.Box("ftyp", SyntheticHeif.Ascii("heic"), SyntheticHeif.U32(0))));
	}

	[TestMethod]
	public void Parse_BoxLargerThanFile_Throws()
	{
		var bytes = SingleImage(out _).Build();
		bytes[0] = 0x7F; // ftyp claims 2 GB
		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse(bytes));
	}

	[TestMethod]
	public void Parse_LargeSizeBox_IsRead()
	{
		// A 'free' box with the 64 bit size form in front of a valid file
		var free = SyntheticHeif.Concat(SyntheticHeif.U32(1), SyntheticHeif.Ascii("free"),
			SyntheticHeif.U32(0), SyntheticHeif.U32(20), new byte[4]);
		var file = SyntheticHeif.Concat(free, SingleImage(out _).Build());

		// iloc offsets in the file are absolute, so they are off by the prefix: the parse must
		// still succeed and only reading the item data can fail
		var container = HeifContainer.Parse(file);
		Assert.AreEqual(1u, container.PrimaryItemId);
	}

	[TestMethod]
	public void Parse_EveryTruncation_ThrowsOnlyKnownExceptions()
	{
		var heif = new SyntheticHeif { Primary = 5 };
		var tileIspe = heif.AddProperty(SyntheticHeif.Ispe(64, 64));
		var gridIspe = heif.AddProperty(SyntheticHeif.Ispe(128, 64));
		var hvcc = heif.AddProperty(HvcCBox());
		var irot = heif.AddProperty(SyntheticHeif.Irot(1));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19, 30), true, 0, tileIspe, hvcc);
		heif.AddItem(2, "hvc1", SyntheticHeif.Nal(19, 30), true, 0, tileIspe, hvcc);
		heif.AddItem(5, "grid", SyntheticHeif.Grid(1, 2, 128, 64), false, 1, gridIspe, irot);
		heif.AddReference("dimg", 5, 1, 2);
		var bytes = heif.Build();

		var rejected = 0;
		for ( var length = 0; length < bytes.Length; length++ )
		{
			try
			{
				HeifContainer.Parse(bytes[..length]).ResolvePrimaryImage();
			}
			catch ( Exception exception ) when ( exception is InvalidDataException
													 or NotSupportedException )
			{
				rejected++; // expected for a truncated file
			}
		}

		Assert.IsGreaterThan(0, rejected);
	}

	[TestMethod]
	public void Parse_EveryCorruptByte_ThrowsOnlyKnownExceptions()
	{
		var heif = new SyntheticHeif { Primary = 5 };
		var tileIspe = heif.AddProperty(SyntheticHeif.Ispe(64, 64));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19, 30), true, 0, tileIspe, hvcc);
		heif.AddItem(5, "grid", SyntheticHeif.Grid(1, 1, 64, 64), false, 1, tileIspe);
		heif.AddReference("dimg", 5, 1);
		var bytes = heif.Build();

		var rejected = 0;
		foreach ( var value in CorruptValues )
		{
			for ( var i = 0; i < bytes.Length; i++ )
			{
				var copy = ( byte[] ) bytes.Clone();
				copy[i] = value;
				try
				{
					var container = HeifContainer.Parse(copy);
					var image = container.ResolvePrimaryImage();
					if ( image is CodedImageNode coded )
					{
						coded.Config.SplitNalUnits(coded.Data);
					}
				}
				catch ( Exception exception ) when ( exception is InvalidDataException
														 or NotSupportedException )
				{
					rejected++; // expected: a corrupt byte must never surface as another exception type
				}
			}
		}

		Assert.IsGreaterThan(0, rejected);
	}

	private static readonly byte[] CorruptValues = [0x00, 0xFF, 0x80];

	/// <summary>The small in-memory samples resolve to coded or grid images with usable parameter sets</summary>
	[TestMethod]
	public void Parse_Samples_ResolveToCodedOrGridImages()
	{
		foreach ( var (file, bytes) in HeicSamples.All() )
		{
			var container = HeifContainer.Parse(bytes);
			var image = container.ResolvePrimaryImage();
			Assert.IsGreaterThan(0, image.Width, file);
			Assert.IsGreaterThan(0, image.Height, file);
			foreach ( var coded in Coded(image) )
			{
				var nals = coded.Config.SplitNalUnits(coded.Data);
				Assert.IsNotEmpty(nals, file);
				Assert.Contains(n => n.Type == HevcConfig.NalSps, coded.Config.ParameterSets, file);
				Assert.Contains(n => n.Type is >= 16 and <= 21, nals, file);
			}
		}
	}

	private static System.Collections.Generic.IEnumerable<CodedImageNode> Coded(HeifImageNode node)
	{
		switch ( node )
		{
			case CodedImageNode coded:
				yield return coded;
				break;
			case GridImageNode grid:
				foreach ( var tile in grid.Tiles.SelectMany(Coded) )
				{
					yield return tile;
				}

				break;
			case OverlayImageNode overlay:
				foreach ( var layer in overlay.Layers.SelectMany(l => Coded(l.Image)) )
				{
					yield return layer;
				}

				break;
		}
	}

	private static byte[] U64(ulong value) =>
		SyntheticHeif.Concat(SyntheticHeif.U32(( uint ) ( value >> 32 )), SyntheticHeif.U32(( uint ) value));

	/// <summary>A file with a hand written iloc: ftyp, meta and some padding to read from</summary>
	private static byte[] FileWithIloc(byte[] iloc)
	{
		var ftyp = SyntheticHeif.Box("ftyp", SyntheticHeif.Ascii("heic"), SyntheticHeif.U32(0),
			SyntheticHeif.Ascii("mif1"));
		var meta = SyntheticHeif.FullBox("meta", 0, 0, iloc);
		return SyntheticHeif.Concat(ftyp, meta, new byte[16]);
	}


	[TestMethod]
	public void ReadItemData_IlocVersion2_ReadsFromTheFile()
	{
		var entry = SyntheticHeif.Concat(SyntheticHeif.U32(1), SyntheticHeif.U16(0), SyntheticHeif.U16(0),
			SyntheticHeif.U32(0), SyntheticHeif.U16(1), SyntheticHeif.U32(4), SyntheticHeif.U32(4));
		var file = FileWithIloc(SyntheticHeif.FullBox("iloc", 2, 0, [0x44, 0x40], SyntheticHeif.U32(1), entry));

		var data = HeifContainer.Parse(file).ReadItemData(1);

		Assert.AreSequenceEqual(file[4..8], data);
	}

	[TestMethod]
	public void ReadItemData_IlocVersion0_ReadsFromTheFile()
	{
		var entry = SyntheticHeif.Concat(SyntheticHeif.U16(1), SyntheticHeif.U16(0), SyntheticHeif.U32(0),
			SyntheticHeif.U16(1), SyntheticHeif.U32(4), SyntheticHeif.U32(4));
		var file = FileWithIloc(SyntheticHeif.FullBox("iloc", 0, 0, [0x44, 0x40], SyntheticHeif.U16(1), entry));

		Assert.AreSequenceEqual(file[4..8], HeifContainer.Parse(file).ReadItemData(1));
	}

	[TestMethod]
	public void ReadItemData_OffsetOverflow_Throws()
	{
		var entry = SyntheticHeif.Concat(SyntheticHeif.U16(1), SyntheticHeif.U16(0), SyntheticHeif.U16(0),
			U64(ulong.MaxValue - 4), SyntheticHeif.U16(1), U64(100), U64(1));
		var file = FileWithIloc(SyntheticHeif.FullBox("iloc", 1, 0, [0x88, 0x80], SyntheticHeif.U16(1), entry));

		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse(file).ReadItemData(1));
	}

	[TestMethod]
	public void ReadItemData_ManyExtentsTogetherLargerThanTheFile_Throws()
	{
		static byte[] Build(uint length)
		{
			var extent = SyntheticHeif.Concat(SyntheticHeif.U32(0), SyntheticHeif.U32(length));
			var entry = SyntheticHeif.Concat(SyntheticHeif.U16(1), SyntheticHeif.U16(0), SyntheticHeif.U16(0),
				SyntheticHeif.U32(0), SyntheticHeif.U16(2), extent, extent);
			return FileWithIloc(SyntheticHeif.FullBox("iloc", 1, 0, [0x44, 0x40], SyntheticHeif.U16(1), entry));
		}

		// each extent fits in the file, the two together do not
		var file = Build(( uint ) ( Build(1).Length / 2 + 1 ));

		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse(file).ReadItemData(1));
	}


	[TestMethod]
	public void Parse_AllPropertyTypes_AreRecognised()
	{
		var heif = new SyntheticHeif();
		var p = new[]
		{
			heif.AddProperty(SyntheticHeif.Ispe(8, 8)), heif.AddProperty(HvcCBox()),
			heif.AddProperty(SyntheticHeif.Nclx(1, 1, 1, true)),
			heif.AddProperty(SyntheticHeif.Box("colr", SyntheticHeif.Ascii("prof"), [1, 2, 3])),
			heif.AddProperty(SyntheticHeif.Irot(1)), heif.AddProperty(SyntheticHeif.Imir(1)),
			heif.AddProperty(SyntheticHeif.Clap(4, 1, 4, 1, 0, 1, 0, 1)),
			heif.AddProperty(SyntheticHeif.AuxC("urn:x")), heif.AddProperty(SyntheticHeif.Pixi(8, 8, 8)),
			heif.AddProperty(SyntheticHeif.Unknown("abcd"))
		};
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, [.. p.Select(i => new PropRef(i))]);

		var types = HeifContainer.Parse(heif.Build()).Items[1].Properties.Select(x => x.GetType()).ToList();

		Assert.HasCount(10, types);
		Assert.Contains(typeof(PixelInformation), types);
		Assert.Contains(typeof(AuxiliaryType), types);
		Assert.Contains(typeof(CleanAperture), types);
		Assert.Contains(typeof(UnknownProperty), types);
		Assert.AreEqual(2, types.Count(t => t == typeof(ColourInformation)));
	}


	[TestMethod]
	[DataRow("hev1", true)]
	[DataRow("grid", false)]
	[DataRow("iovl", false)]
	[DataRow("av01", false)]
	public void ResolvePrimaryImage_NoPitm_PicksTheFirstVisibleImageItem(string type, bool resolves)
	{
		var heif = new SyntheticHeif { Primary = null };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(2, "Exif", [0, 0, 0, 0], false);
		heif.AddItem(3, type, SyntheticHeif.Nal(19), false, 0, ispe, hvcc);
		var container = HeifContainer.Parse(heif.Build());

		if ( resolves )
		{
			Assert.AreEqual(3u, container.ResolvePrimaryImage().ItemId);
		}
		else
		{
			Assert.ThrowsExactly<InvalidDataException>(() => container.ResolvePrimaryImage());
		}
	}

	[TestMethod]
	public void ResolvePrimaryImage_NoImageItems_Throws()
	{
		var heif = new SyntheticHeif { Primary = null };
		heif.AddItem(1, "Exif", [0, 0, 0, 0]);
		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse(heif.Build()).ResolvePrimaryImage());
	}

	[TestMethod]
	public void ResolveImage_GridReferringToItself_IsTooDeep()
	{
		var heif = new SyntheticHeif { Primary = 10 };
		heif.AddItem(10, "grid", SyntheticHeif.Grid(1, 1, 8, 8), false, 1);
		heif.AddReference("dimg", 10, 10);

		Assert.ThrowsExactly<InvalidDataException>(() => HeifContainer.Parse(heif.Build()).ResolveImage(10));
	}

	private static SyntheticHeif OverlayHeif(byte[] overlay)
	{
		var heif = new SyntheticHeif { Primary = 9 };
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(9, "iovl", overlay, false, 1);
		heif.AddReference("dimg", 9, 1);
		return heif;
	}

	[TestMethod]
	public void ResolveImage_OverlayWithWideFields_ReadsFourByteValues()
	{
		var overlay = SyntheticHeif.Concat([0, 1], SyntheticHeif.U16(1), SyntheticHeif.U16(2),
			SyntheticHeif.U16(3), SyntheticHeif.U16(4), SyntheticHeif.U32(70000), SyntheticHeif.U32(30),
			SyntheticHeif.U32(0xFFFFFFFE), SyntheticHeif.U32(12));

		var node = ( OverlayImageNode ) HeifContainer.Parse(OverlayHeif(overlay).Build()).ResolveImage(9);

		Assert.AreEqual(70000, node.Width);
		Assert.AreEqual(30, node.Height);
		Assert.AreEqual(-2, node.Layers[0].X);
		Assert.AreEqual(12, node.Layers[0].Y);
	}

	[TestMethod]
	public void ResolveImage_OverlayVersionOne_IsNotSupported()
	{
		var overlay = SyntheticHeif.Concat([1, 0], new byte[16]);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			HeifContainer.Parse(OverlayHeif(overlay).Build()).ResolveImage(9));
	}

	[TestMethod]
	public void GetAuxiliaryImages_ItemWithoutAuxC_OrMissingItem_HasEmptyType()
	{
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(8, 8));
		var hvcc = heif.AddProperty(HvcCBox());
		var aux = heif.AddProperty(SyntheticHeif.AuxC("urn:alpha"));
		heif.AddItem(1, "hvc1", SyntheticHeif.Nal(19), false, 0, ispe, hvcc);
		heif.AddItem(2, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc);
		heif.AddItem(3, "hvc1", SyntheticHeif.Nal(19), true, 0, ispe, hvcc, aux);
		heif.AddReference("auxl", 2, 1);
		heif.AddReference("auxl", 3, 1);
		heif.AddReference("auxl", 99, 1);

		var result = HeifContainer.Parse(heif.Build()).GetAuxiliaryImages(1);

		Assert.AreSequenceEqual(new[] { ( 2u, "" ), ( 3u, "urn:alpha" ), ( 99u, "" ) }, result.ToArray());
	}
}
