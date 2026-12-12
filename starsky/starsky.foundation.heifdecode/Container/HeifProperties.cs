using System.Collections.Generic;

namespace starsky.foundation.heifdecode.Container;

/// <summary>An item property from the 'ipco' box, tagged with whether the file marks it essential</summary>
internal abstract record HeifProperty
{
	/// <summary>A reader that does not understand an essential property must not show the item</summary>
	public bool Essential { get; init; }
}

/// <summary>ispe</summary>
internal sealed record ImageSpatialExtents(uint Width, uint Height) : HeifProperty;

/// <summary>colr: either nclx numbers or an ICC profile</summary>
internal sealed record ColourInformation(
	string ColourType,
	ushort Primaries,
	ushort Transfer,
	ushort Matrix,
	bool FullRange,
	byte[]? IccProfile) : HeifProperty;

/// <summary>irot: counter clockwise quarter turns</summary>
internal sealed record ImageRotation(int QuarterTurns) : HeifProperty
{
	public int Degrees => QuarterTurns * 90;
}

/// <summary>imir: Axis 0 mirrors around a vertical axis (left/right), 1 around a horizontal axis (top/bottom)</summary>
internal sealed record ImageMirror(int Axis) : HeifProperty;

/// <summary>clap: the crop as fractions, offsets are of the aperture centre from the image centre</summary>
internal sealed record CleanAperture(
	uint WidthNumerator,
	uint WidthDenominator,
	uint HeightNumerator,
	uint HeightDenominator,
	int HorizontalOffsetNumerator,
	uint HorizontalOffsetDenominator,
	int VerticalOffsetNumerator,
	uint VerticalOffsetDenominator) : HeifProperty;

/// <summary>auxC: e.g. urn:mpeg:hevc:2015:auxid:1 for alpha, urn:com:apple:photo:2018:aux:... for Apple</summary>
internal sealed record AuxiliaryType(string Type, byte[] SubType) : HeifProperty;

/// <summary>pixi</summary>
internal sealed record PixelInformation(IReadOnlyList<int> BitsPerChannel) : HeifProperty;

/// <summary>hvcC</summary>
internal sealed record HevcConfigProperty(HevcConfig Config) : HeifProperty;

internal sealed record UnknownProperty(string Type) : HeifProperty;
