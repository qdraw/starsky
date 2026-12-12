using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace starsky.foundation.heifdecode.Container;

/// <summary>
///     The 'meta' box of a HEIF file: items, where their bytes are, how they refer to each
///     other and their properties. Only metadata is read at parse time; item bytes are copied
///     out by <see cref="ReadItemData" />.
/// </summary>
internal sealed class HeifContainer
{
	/// <summary>Guards against a hostile ispe/grid asking for a multi gigabyte decode</summary>
	internal const long MaxPixels = 1L << 27;

	private const int MaxResolveDepth = 8;

	private readonly byte[] _data;
	private readonly Dictionary<uint, HeifItem> _items = new();
	private readonly Dictionary<uint, HeifLocation> _locations = new();
	private readonly List<HeifReference> _references = [];
	private (int Start, int End)? _idat;

	private HeifContainer(byte[] data)
	{
		_data = data;
	}

	public string MajorBrand { get; private set; } = string.Empty;
	public IReadOnlyList<string> CompatibleBrands { get; private set; } = [];
	public string HandlerType { get; private set; } = string.Empty;
	public uint? PrimaryItemId { get; private set; }
	public IReadOnlyDictionary<uint, HeifItem> Items => _items;

	public static HeifContainer Parse(byte[] data)
	{
		var container = new HeifContainer(data);
		var reader = new ByteReader(data);
		var sawFtyp = false;
		var sawMeta = false;
		while ( BoxReader.TryRead(reader, out var box) )
		{
			switch ( box.Type )
			{
				case "ftyp":
					container.ParseFtyp(box);
					sawFtyp = true;
					break;
				case "meta" when !sawMeta:
					container.ParseMeta(box);
					sawMeta = true;
					break;
			}

			reader.Position = box.End;
		}

		if ( !sawFtyp || !sawMeta )
		{
			throw new InvalidDataException("Not a HEIF file: ftyp or meta box is missing");
		}

		return container;
	}

	private void ParseFtyp(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		MajorBrand = r.FourCc();
		r.Skip(4); // minor_version
		var brands = new List<string>();
		while ( r.Remaining >= 4 )
		{
			brands.Add(r.FourCc());
		}

		CompatibleBrands = brands;
	}

	private void ParseMeta(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		r.FullBoxHeader();
		// ipma needs the whole ipco, so properties are linked after all children are read
		var ipco = new List<HeifProperty>();
		var ipmaBoxes = new List<BoxHeader>();
		while ( BoxReader.TryRead(r, out var child) )
		{
			switch ( child.Type )
			{
				case "hdlr":
					ParseHdlr(child);
					break;
				case "pitm":
					ParsePitm(child);
					break;
				case "iinf":
					ParseIinf(child);
					break;
				case "iloc":
					ParseIloc(child);
					break;
				case "iref":
					ParseIref(child);
					break;
				case "idat":
					_idat = (child.ContentStart, child.End);
					break;
				case "iprp":
					ParseIprp(child, ipco, ipmaBoxes);
					break;
			}

			r.Position = child.End;
		}

		foreach ( var ipma in ipmaBoxes )
		{
			ParseIpma(ipma, ipco);
		}
	}

	private void ParseHdlr(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		r.FullBoxHeader();
		r.Skip(4); // pre_defined
		HandlerType = r.FourCc();
	}

	private void ParsePitm(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		var (version, _) = r.FullBoxHeader();
		PrimaryItemId = version == 0 ? r.U16() : r.U32();
	}

	private void ParseIinf(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		var (version, _) = r.FullBoxHeader();
		if ( version == 0 )
		{
			r.U16();
		}
		else
		{
			r.U32();
		}

		while ( BoxReader.TryRead(r, out var infe) )
		{
			if ( infe.Type == "infe" )
			{
				ParseInfe(infe);
			}

			r.Position = infe.End;
		}
	}

	private void ParseInfe(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		var (version, flags) = r.FullBoxHeader();
		if ( version < 2 )
		{
			// Versions 0 and 1 have no item type: not an image item this decoder knows
			return;
		}

		var id = version == 2 ? r.U16() : r.U32();
		r.U16(); // item_protection_index
		var type = r.FourCc();
		_items[id] = new HeifItem { Id = id, Type = type, IsHidden = ( flags & 1 ) != 0 };
	}

	private void ParseIloc(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		var (version, _) = r.FullBoxHeader();
		if ( version > 2 )
		{
			throw new NotSupportedException($"iloc version {version}");
		}

		var sizes = r.U8();
		var offsetSize = sizes >> 4;
		var lengthSize = sizes & 0xF;
		sizes = r.U8();
		var baseOffsetSize = sizes >> 4;
		var indexSize = version is 1 or 2 ? sizes & 0xF : 0;
		var count = version < 2 ? r.U16() : r.U32();
		// An entry is at least 6 bytes: stops a huge count from spinning on empty reads
		if ( count > r.Remaining / 6 )
		{
			throw new InvalidDataException("iloc item count does not fit in the box");
		}

		for ( var i = 0; i < count; i++ )
		{
			var id = version < 2 ? r.U16() : r.U32();
			var method = version is 1 or 2 ? r.U16() & 0xF : 0;
			r.U16(); // data_reference_index: 0 = this file
			var baseOffset = r.UnsignedOfSize(baseOffsetSize);
			int extentCount = r.U16();
			var extents = new List<HeifExtent>(extentCount);
			for ( var e = 0; e < extentCount; e++ )
			{
				r.UnsignedOfSize(indexSize); // extent_index only matters for construction method 2
				var offset = r.UnsignedOfSize(offsetSize);
				var length = r.UnsignedOfSize(lengthSize);
				extents.Add(new HeifExtent(offset, length));
			}

			_locations[id] = new HeifLocation(id, method, baseOffset, extents);
		}
	}

	private void ParseIref(BoxHeader box)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		var (version, _) = r.FullBoxHeader();
		while ( BoxReader.TryRead(r, out var reference) )
		{
			var body = new ByteReader(_data, reference.ContentStart, reference.End);
			var from = version == 0 ? body.U16() : body.U32();
			int count = body.U16();
			var to = new List<uint>(count);
			for ( var i = 0; i < count; i++ )
			{
				to.Add(version == 0 ? body.U16() : body.U32());
			}

			_references.Add(new HeifReference(reference.Type, from, to));
			r.Position = reference.End;
		}
	}

	private void ParseIprp(BoxHeader box, List<HeifProperty> ipco, List<BoxHeader> ipmaBoxes)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		while ( BoxReader.TryRead(r, out var child) )
		{
			switch ( child.Type )
			{
				case "ipco":
					var c = new ByteReader(_data, child.ContentStart, child.End);
					while ( BoxReader.TryRead(c, out var property) )
					{
						ipco.Add(ParseProperty(property));
						c.Position = property.End;
					}

					break;
				case "ipma":
					ipmaBoxes.Add(child);
					break;
			}

			r.Position = child.End;
		}
	}

	// A lookup instead of a string switch: the compiler hashes switch cases, which leaves
	// hash-collision branches that no real file can reach
	private static readonly Dictionary<string, Func<ByteReader, HeifProperty>> PropertyParsers =
		new()
		{
			["ispe"] = r =>
			{
				r.FullBoxHeader();
				return new ImageSpatialExtents(r.U32(), r.U32());
			},
			["hvcC"] = r => new HevcConfigProperty(HevcConfig.Parse(r)),
			["colr"] = ParseColr,
			["irot"] = r => new ImageRotation(r.U8() & 3),
			["imir"] = r => new ImageMirror(r.U8() & 1),
			["clap"] = r => new CleanAperture(r.U32(), r.U32(), r.U32(), r.U32(), r.S32(),
				r.U32(), r.S32(), r.U32()),
			["auxC"] = r =>
			{
				r.FullBoxHeader();
				return new AuxiliaryType(r.CString(), r.Rest());
			},
			["pixi"] = ParsePixi
		};

	private HeifProperty ParseProperty(BoxHeader box)
	{
		if ( !PropertyParsers.TryGetValue(box.Type, out var parser) )
		{
			return new UnknownProperty(box.Type);
		}

		return parser(new ByteReader(_data, box.ContentStart, box.End));
	}

	private static PixelInformation ParsePixi(ByteReader r)
	{
		r.FullBoxHeader();
		var channels = r.U8();
		var bits = new List<int>(channels);
		for ( var i = 0; i < channels; i++ )
		{
			bits.Add(r.U8());
		}

		return new PixelInformation(bits);
	}

	private static ColourInformation ParseColr(ByteReader r)
	{
		var type = r.FourCc();
		if ( type == "nclx" )
		{
			return new ColourInformation(type, r.U16(), r.U16(), r.U16(), ( r.U8() & 0x80 ) != 0,
				null);
		}

		return new ColourInformation(type, 0, 0, 0, false, r.Rest());
	}

	private void ParseIpma(BoxHeader box, List<HeifProperty> ipco)
	{
		var r = new ByteReader(_data, box.ContentStart, box.End);
		var (version, flags) = r.FullBoxHeader();
		var entries = r.U32();
		if ( entries > r.Remaining / 3 )
		{
			throw new InvalidDataException("ipma entry count does not fit in the box");
		}

		for ( var i = 0; i < entries; i++ )
		{
			var id = version < 1 ? r.U16() : r.U32();
			int associations = r.U8();
			for ( var a = 0; a < associations; a++ )
			{
				var (essential, index) = ReadAssociation(r, ( flags & 1 ) != 0);

				// Index 0 means "no property"; an index past ipco is a corrupt file
				if ( index == 0 )
				{
					continue;
				}

				if ( index > ipco.Count )
				{
					throw new InvalidDataException("ipma refers to a missing property");
				}

				if ( _items.TryGetValue(id, out var item) )
				{
					item.Properties.Add(ipco[index - 1] with { Essential = essential });
				}
			}
		}
	}

	private static (bool Essential, int Index) ReadAssociation(ByteReader r, bool wide)
	{
		if ( wide )
		{
			var value = r.U16();
			return (( value & 0x8000 ) != 0, value & 0x7FFF);
		}

		var small = r.U8();
		return (( small & 0x80 ) != 0, small & 0x7F);
	}

	/// <summary>Items that <paramref name="from" /> refers to with this reference type (dimg, thmb, auxl, cdsc)</summary>
	public IReadOnlyList<uint> GetReferences(string type, uint from)
	{
		return _references.Where(r => r.Type == type && r.From == from).SelectMany(r => r.To)
			.ToList();
	}

	/// <summary>Items that refer to <paramref name="to" />, e.g. thumbnails or auxiliary images of an image</summary>
	public IReadOnlyList<uint> GetReferencedBy(string type, uint to)
	{
		return _references.Where(r => r.Type == type && r.To.Contains(to)).Select(r => r.From)
			.ToList();
	}

	/// <summary>Copies the bytes of an item out of the file (all extents, in order)</summary>
	/// <exception cref="InvalidDataException">No location, or an extent outside its source</exception>
	public byte[] ReadItemData(uint itemId)
	{
		return ReadItemDataAt(itemId, 0);
	}

	private byte[] ReadItemDataAt(uint itemId, int depth)
	{
		if ( depth > MaxResolveDepth )
		{
			throw new InvalidDataException("Item data refers to itself");
		}

		if ( !_locations.TryGetValue(itemId, out var location) )
		{
			throw new InvalidDataException($"Item {itemId} has no data location");
		}

		var (source, sourceStart, sourceEnd) = LocateSource(location, itemId, depth);

		var output = new MemoryStream();
		foreach ( var extent in location.Extents )
		{
			var (offset, length) = ExtentRange(location, extent, ( ulong ) ( sourceEnd - sourceStart ));

			// The total can never legitimately exceed the file; stops many extents of one big range
			if ( output.Length + ( long ) length > _data.Length )
			{
				throw new InvalidDataException("Item data is larger than the file");
			}

			output.Write(source, sourceStart + ( int ) offset, ( int ) length);
		}

		return output.ToArray();
	}

	private (byte[] Source, int Start, int End) LocateSource(HeifLocation location, uint itemId, int depth)
	{
		switch ( location.ConstructionMethod )
		{
			case 0:
				return (_data, 0, _data.Length);
			case 1:
				return _idat == null ? throw new InvalidDataException("Item data is in idat, but there is no idat box") : (_data, _idat.Value.Start, _idat.Value.End);

			case 2:
				// The extents are relative to the data of the item that this one 'iloc'-refers to
				var references = GetReferences("iloc", itemId);
				var baseId = references.Count > 0 ? references[0] : 0u;
				var source = ReadItemDataAt(baseId, depth + 1);
				return (source, 0, source.Length);
			default:
				throw new NotSupportedException(
					$"iloc construction method {location.ConstructionMethod}");
		}
	}

	private static (ulong Offset, ulong Length) ExtentRange(HeifLocation location, HeifExtent extent,
		ulong available)
	{
		ulong offset;
		try
		{
			offset = checked(location.BaseOffset + extent.Offset);
		}
		catch ( OverflowException )
		{
			throw new InvalidDataException("Extent offset overflows");
		}

		if ( offset > available )
		{
			throw new InvalidDataException("Extent starts after the end of its data");
		}

		var length = extent.Length == 0 ? available - offset : extent.Length;
		if ( length > available - offset )
		{
			throw new InvalidDataException("Extent runs past the end of its data");
		}

		return (offset, length);
	}

	/// <summary>The image the file wants shown: 'pitm', else the first visible image item</summary>
	public HeifImageNode ResolvePrimaryImage()
	{
		var id = PrimaryItemId ?? _items.Values.OrderBy(i => i.Id)
			.FirstOrDefault(i => !i.IsHidden && IsImageType(i.Type))?.Id;
		return id == null ? throw new InvalidDataException("The file has no primary image") : ResolveImage(id.Value);
	}

	public HeifImageNode ResolveImage(uint itemId)
	{
		return ResolveImage(itemId, 0);
	}

	private static bool IsImageType(string type) => type is "hvc1" or "hev1" or "grid" or "iovl";

	private HeifImageNode ResolveImage(uint itemId, int depth)
	{
		if ( depth > MaxResolveDepth )
		{
			throw new InvalidDataException("Derived images are nested too deep");
		}

		if ( !_items.TryGetValue(itemId, out var item) )
		{
			throw new InvalidDataException($"Item {itemId} does not exist");
		}

		// Not understanding an essential property means the item cannot be shown correctly
		var unknown = item.Properties.OfType<UnknownProperty>().FirstOrDefault(p => p.Essential);
		if ( unknown != null )
		{
			throw new NotSupportedException($"Essential item property '{unknown.Type}'");
		}

		var transforms = item.Properties
			.Where(p => p is CleanAperture or ImageRotation or ImageMirror).ToList();
		var colour = item.Property<ColourInformation>();

		switch ( item.Type )
		{
			case "hvc1":
			case "hev1":
				var extents = item.Property<ImageSpatialExtents>() ??
							  throw new InvalidDataException($"Image item {itemId} has no ispe");
				var config = item.Property<HevcConfigProperty>() ??
							 throw new InvalidDataException($"Image item {itemId} has no hvcC");
				var (w, h) = CheckSize(extents.Width, extents.Height);
				return new CodedImageNode
				{
					ItemId = itemId,
					Width = w,
					Height = h,
					Transforms = transforms,
					Colour = colour,
					Config = config.Config,
					Data = ReadItemData(itemId)
				};
			case "grid":
				return ResolveGrid(item, transforms, colour, depth);
			case "iovl":
				return ResolveOverlay(item, transforms, colour, depth);
			default:
				throw new NotSupportedException($"Image item type '{item.Type}'");
		}
	}

	private static (int Width, int Height) CheckSize(ulong width, ulong height)
	{
		if ( width == 0 || height == 0 || width * height > ( ulong ) MaxPixels ||
			 width > int.MaxValue || height > int.MaxValue )
		{
			throw new InvalidDataException($"Image size {width}x{height} is not supported");
		}

		return (( int ) width, ( int ) height);
	}

	private GridImageNode ResolveGrid(HeifItem item, List<HeifProperty> transforms,
		ColourInformation? colour, int depth)
	{
		var r = new ByteReader(ReadItemData(item.Id));
		var version = r.U8();
		if ( version != 0 )
		{
			throw new NotSupportedException($"grid version {version}");
		}

		var flags = r.U8();
		var rows = r.U8() + 1;
		var columns = r.U8() + 1;
		var wide = ( flags & 1 ) != 0;
		var (width, height) = CheckSize(wide ? r.U32() : r.U16(), wide ? r.U32() : r.U16());

		var tileIds = GetReferences("dimg", item.Id);
		if ( tileIds.Count != rows * columns )
		{
			throw new InvalidDataException(
				$"Grid is {columns}x{rows} but refers to {tileIds.Count} tiles");
		}

		return new GridImageNode
		{
			ItemId = item.Id,
			Width = width,
			Height = height,
			Transforms = transforms,
			Colour = colour,
			Rows = rows,
			Columns = columns,
			Tiles = tileIds.Select(id => ResolveImage(id, depth + 1)).ToList()
		};
	}

	private OverlayImageNode ResolveOverlay(HeifItem item, List<HeifProperty> transforms,
		ColourInformation? colour, int depth)
	{
		var r = new ByteReader(ReadItemData(item.Id));
		var version = r.U8();
		if ( version != 0 )
		{
			throw new NotSupportedException($"iovl version {version}");
		}

		var wide = ( r.U8() & 1 ) != 0;
		var fill = new ushort[] { r.U16(), r.U16(), r.U16(), r.U16() };
		var (width, height) = CheckSize(wide ? r.U32() : r.U16(), wide ? r.U32() : r.U16());

		var layerIds = GetReferences("dimg", item.Id);
		var layers = new List<OverlayLayer>(layerIds.Count);
		foreach ( var id in layerIds )
		{
			var x = wide ? r.S32() : r.S16();
			var y = wide ? r.S32() : r.S16();
			layers.Add(new OverlayLayer(ResolveImage(id, depth + 1), x, y));
		}

		return new OverlayImageNode
		{
			ItemId = item.Id,
			Width = width,
			Height = height,
			Transforms = transforms,
			Colour = colour,
			CanvasFill = fill,
			Layers = layers
		};
	}

	/// <summary>Thumbnail items of an image ('thmb' references point from thumbnail to master)</summary>
	public IReadOnlyList<uint> GetThumbnailIds(uint masterId) => GetReferencedBy("thmb", masterId);

	/// <summary>Auxiliary images (alpha, depth, gain map) of an image, with their auxC type</summary>
	public IReadOnlyList<(uint Id, string AuxType)> GetAuxiliaryImages(uint masterId)
	{
		return GetReferencedBy("auxl", masterId).Select(id => (id,
			_items.TryGetValue(id, out var item)
				? item.Property<AuxiliaryType>()?.Type ?? string.Empty
				: string.Empty)).ToList();
	}
}
