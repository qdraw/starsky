using System.Collections.Generic;

namespace starsky.foundation.heifdecode.Container;

/// <summary>
///     An image item resolved to what is needed to decode it. Pixels are not decoded here;
///     <see cref="CodedImageNode" /> only carries the HEVC bitstream.
/// </summary>
internal abstract record HeifImageNode
{
	public required uint ItemId { get; init; }

	/// <summary>Size before <see cref="Transforms" /> are applied</summary>
	public required int Width { get; init; }

	public required int Height { get; init; }

	/// <summary>clap, irot and imir in the order the file lists them; the order is the order of application</summary>
	public IReadOnlyList<HeifProperty> Transforms { get; init; } = [];

	public ColourInformation? Colour { get; init; }
}

/// <summary>An HEVC coded image (item type hvc1)</summary>
internal sealed record CodedImageNode : HeifImageNode
{
	public required HevcConfig Config { get; init; }

	/// <summary>Length prefixed NAL units of the picture; see <see cref="HevcConfig.SplitNalUnits" /></summary>
	public required byte[] Data { get; init; }
}

/// <summary>A grid of equally sized tiles, row by row (item type grid)</summary>
internal sealed record GridImageNode : HeifImageNode
{
	public required int Rows { get; init; }
	public required int Columns { get; init; }
	public required IReadOnlyList<HeifImageNode> Tiles { get; init; }
}

internal sealed record OverlayLayer(HeifImageNode Image, int X, int Y);

/// <summary>Images placed on a canvas (item type iovl)</summary>
internal sealed record OverlayImageNode : HeifImageNode
{
	/// <summary>Background red, green, blue and alpha, 16 bit each</summary>
	public required IReadOnlyList<ushort> CanvasFill { get; init; }

	public required IReadOnlyList<OverlayLayer> Layers { get; init; }
}
