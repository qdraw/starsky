using System.Collections.Generic;

namespace starsky.foundation.heifdecode.Container;

/// <summary>An entry of the 'iinf' box with its properties from 'ipco'/'ipma'</summary>
internal sealed class HeifItem
{
	public required uint Id { get; init; }

	/// <summary>hvc1, grid, iovl, Exif, mime, ...</summary>
	public required string Type { get; init; }

	/// <summary>Thumbnails, grid tiles and auxiliary images are hidden: not meant to be shown alone</summary>
	public bool IsHidden { get; init; }

	/// <summary>In the order the file associates them (transform order matters)</summary>
	public List<HeifProperty> Properties { get; } = [];

	public T? Property<T>() where T : HeifProperty
	{
		foreach ( var property in Properties )
		{
			if ( property is T match )
			{
				return match;
			}
		}

		return null;
	}
}

/// <param name="Offset">Relative to the base offset of the item</param>
/// <param name="Length">0 means up to the end of the data source</param>
internal readonly record struct HeifExtent(ulong Offset, ulong Length);

/// <param name="ConstructionMethod">0 = file offset, 1 = 'idat' box, 2 = inside another item</param>
internal sealed record HeifLocation(
	uint ItemId,
	int ConstructionMethod,
	ulong BaseOffset,
	IReadOnlyList<HeifExtent> Extents);

internal sealed record HeifReference(string Type, uint From, IReadOnlyList<uint> To);
