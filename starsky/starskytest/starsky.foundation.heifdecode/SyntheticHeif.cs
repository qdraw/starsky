using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>An index into the property list (1 based, like ipma) and whether the file marks it essential</summary>
internal readonly record struct PropRef(int Index, bool Essential = false)
{
	public static implicit operator PropRef(int index) => new(index);
}

/// <summary>
///     Builds small HEIF files in memory: ftyp, meta (hdlr, pitm, iinf, iloc, iref, iprp) and an
///     mdat. Item bytes are placed in mdat (iloc method 0) or idat (method 1); method 2 items
///     only point into another item.
/// </summary>
internal sealed class SyntheticHeif
{
	private readonly List<ItemSpec> _items = [];
	private readonly List<byte[]> _properties = [];
	private readonly List<(string Type, uint From, uint[] To)> _references = [];

	public uint? Primary { get; set; } = 1;

	/// <summary>Adds a property box and returns its 1 based index</summary>
	public int AddProperty(byte[] box)
	{
		_properties.Add(box);
		return _properties.Count;
	}

	public void AddItem(uint id, string type, byte[] data, bool hidden = false, int method = 0,
		params PropRef[] properties)
	{
		_items.Add(new ItemSpec(id, type, data, hidden, method, properties, null));
	}

	/// <summary>An item whose iloc extent is a slice of the item it refers to with an 'iloc' reference</summary>
	public void AddItemInsideItem(uint id, string type, ulong offset, ulong length,
		params PropRef[] properties)
	{
		_items.Add(new ItemSpec(id, type, [], false, 2, properties, ( offset, length )));
	}

	public void AddReference(string type, uint from, params uint[] to)
	{
		_references.Add(( type, from, to ));
	}

	public byte[] Build()
	{
		var ftyp = Box("ftyp", Ascii("heic"), U32(0), Ascii("mif1"), Ascii("heic"));

		var mdat = new MemoryStream();
		var idat = new MemoryStream();
		var layout = new List<(ItemSpec Item, ulong Offset, ulong Length)>();
		foreach ( var item in _items )
		{
			if ( item.InsideItem != null )
			{
				layout.Add(( item, item.InsideItem.Value.Offset, item.InsideItem.Value.Length ));
				continue;
			}

			var target = item.Method == 1 ? idat : mdat;
			layout.Add(( item, ( ulong ) target.Position, ( ulong ) item.Data.Length ));
			target.Write(item.Data);
		}

		// Offsets into mdat depend on the size of meta, which has fixed width fields: build twice
		var meta = BuildMeta(layout, idat.ToArray(), 0);
		var meta2 = BuildMeta(layout, idat.ToArray(), ( ulong ) ( ftyp.Length + meta.Length + 8 ));
		return Concat(ftyp, meta2, Box("mdat", mdat.ToArray()));
	}

	private byte[] BuildMeta(List<(ItemSpec Item, ulong Offset, ulong Length)> layout,
		byte[] idat, ulong mdatContentStart)
	{
		var parts = new List<byte[]>
		{
			FullBox("hdlr", 0, 0, U32(0), Ascii("pict"), new byte[12], [0])
		};
		if ( Primary != null )
		{
			parts.Add(FullBox("pitm", 0, 0, U16(( int ) Primary.Value)));
		}

		var infe = _items.Select(i => FullBox("infe", 2, i.Hidden ? 1 : 0, U16(( int ) i.Id),
			U16(0), Ascii(i.Type), [0])).ToList();
		parts.Add(FullBox("iinf", 0, 0, [U16(infe.Count), .. infe]));

		var iloc = new List<byte[]> { new byte[] { 0x44, 0x00 }, U16(layout.Count) };
		foreach ( var ( item, offset, length ) in layout )
		{
			var absolute = item.Method == 0 ? offset + mdatContentStart : offset;
			iloc.Add(Concat(U16(( int ) item.Id), U16(item.Method), U16(0), U16(1),
				U32(( uint ) absolute), U32(( uint ) length)));
		}

		parts.Add(FullBox("iloc", 1, 0, [.. iloc]));

		if ( _references.Count > 0 )
		{
			parts.Add(FullBox("iref", 0, 0, [
				.. _references.Select(r => Box(r.Type, U16(( int ) r.From), U16(r.To.Length),
					Concat([.. r.To.Select(t => U16(( int ) t))])))
			]));
		}

		var ipma = new List<byte[]> { U32(( uint ) _items.Count(i => i.Properties.Length > 0)) };
		foreach ( var item in _items.Where(i => i.Properties.Length > 0) )
		{
			ipma.Add(Concat(U16(( int ) item.Id), [( byte ) item.Properties.Length],
				[.. item.Properties.Select(p => ( byte ) ( ( p.Essential ? 0x80 : 0 ) | p.Index ))]));
		}

		parts.Add(Box("iprp", Box("ipco", [.. _properties]), FullBox("ipma", 0, 0, [.. ipma])));
		if ( idat.Length > 0 )
		{
			parts.Add(Box("idat", idat));
		}

		return FullBox("meta", 0, 0, [.. parts]);
	}

	private sealed record ItemSpec(uint Id, string Type, byte[] Data, bool Hidden, int Method,
		PropRef[] Properties, (ulong Offset, ulong Length)? InsideItem);

	// ---- property boxes ----

	public static byte[] Ispe(uint width, uint height) =>
		FullBox("ispe", 0, 0, U32(width), U32(height));

	/// <param name="nalUnits">Parameter sets of the hvcC (type, bytes without length)</param>
	public static byte[] HvcC(int lengthSize = 4, int bitDepth = 8, int chroma = 1,
		params (int Type, byte[] Data)[] nalUnits)
	{
		var body = new List<byte>
		{
			1, 0x01, 0, 0, 0, 0x60, 0, 0, 0, 0, 0, 0, 93, 0xF0, 0, 0xFC, ( byte ) ( 0xFC | chroma ),
			( byte ) ( 0xF8 | ( bitDepth - 8 ) ), ( byte ) ( 0xF8 | ( bitDepth - 8 ) ), 0, 0,
			( byte ) ( 0x08 | ( lengthSize - 1 ) ), ( byte ) nalUnits.Length
		};
		foreach ( var (type, data) in nalUnits )
		{
			body.Add(( byte ) ( 0x80 | type ));
			body.AddRange(U16(1));
			body.AddRange(U16(data.Length));
			body.AddRange(data);
		}

		return Box("hvcC", [.. body]);
	}

	public static byte[] Nclx(ushort primaries, ushort transfer, ushort matrix, bool fullRange) =>
		Box("colr", Ascii("nclx"), U16(primaries), U16(transfer), U16(matrix),
			[( byte ) ( fullRange ? 0x80 : 0 )]);

	public static byte[] Irot(int quarterTurns) => Box("irot", [( byte ) quarterTurns]);
	public static byte[] Imir(int axis) => Box("imir", [( byte ) axis]);

	public static byte[] Clap(uint wn, uint wd, uint hn, uint hd, int hon, uint hod, int von,
		uint vod) =>
		Box("clap", U32(wn), U32(wd), U32(hn), U32(hd), U32(( uint ) hon), U32(hod),
			U32(( uint ) von), U32(vod));

	public static byte[] AuxC(string type) => FullBox("auxC", 0, 0, Ascii(type), [0]);

	public static byte[] Pixi(params byte[] bits) =>
		FullBox("pixi", 0, 0, [( byte ) bits.Length], bits);

	public static byte[] Unknown(string type) => Box(type, [1, 2, 3]);

	/// <summary>One length prefixed NAL unit with the header of the given type</summary>
	public static byte[] Nal(int type, int payloadLength = 6, int lengthSize = 4)
	{
		var nal = new byte[2 + payloadLength];
		nal[0] = ( byte ) ( type << 1 );
		nal[1] = 1;
		for ( var i = 2; i < nal.Length; i++ )
		{
			nal[i] = ( byte ) ( 0xA0 + i );
		}

		var length = new byte[lengthSize];
		for ( var i = 0; i < lengthSize; i++ )
		{
			length[lengthSize - 1 - i] = ( byte ) ( nal.Length >> ( 8 * i ) );
		}

		return Concat(length, nal);
	}

	public static byte[] Grid(int rows, int columns, uint width, uint height, bool wide = false)
	{
		var head = new byte[] { 0, ( byte ) ( wide ? 1 : 0 ), ( byte ) ( rows - 1 ), ( byte ) ( columns - 1 ) };
		return wide ? Concat(head, U32(width), U32(height)) : Concat(head, U16(( int ) width), U16(( int ) height));
	}

	// ---- primitives ----

	public static byte[] Box(string type, params byte[][] parts) =>
		Concat(U32(( uint ) ( 8 + parts.Sum(p => p.Length) )), Ascii(type), Concat(parts));

	public static byte[] FullBox(string type, int version, int flags, params byte[][] parts) =>
		Box(type, [U32(( uint ) ( ( version << 24 ) | flags )), .. parts]);

	public static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
	public static byte[] U16(int value) => [( byte ) ( value >> 8 ), ( byte ) value];

	public static byte[] U32(uint value) =>
		[( byte ) ( value >> 24 ), ( byte ) ( value >> 16 ), ( byte ) ( value >> 8 ), ( byte ) value];

	public static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(p => p)];
}
