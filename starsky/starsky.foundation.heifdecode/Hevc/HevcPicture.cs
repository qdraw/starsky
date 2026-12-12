using System;
using System.Collections.Generic;
using System.IO;
using starsky.foundation.heifdecode.Container;

namespace starsky.foundation.heifdecode.Hevc;

/// <summary>One slice segment NAL unit: its header and the bytes of slice_segment_data()</summary>
internal sealed record SliceSegment(SliceHeader Header, Rbsp Rbsp)
{
	/// <summary>Slice data in the RBSP (emulation prevention bytes already removed)</summary>
	public ReadOnlySpan<byte> Data => Rbsp.Data.AsSpan(Header.DataOffset);
}

/// <summary>The parameter sets and slice segments of one coded picture (one HEIF image item)</summary>
internal sealed class HevcPicture
{
	public required Sps Sps { get; init; }
	public required Pps Pps { get; init; }
	public required IReadOnlyList<SliceSegment> Slices { get; init; }

	/// <summary>
	///     Reads the parameter sets from the hvcC box and from the picture's own NAL units (the
	///     latter win, they may repeat or replace them) and the slice headers of the picture.
	/// </summary>
	/// <exception cref="InvalidDataException">Corrupt bitstream</exception>
	/// <exception cref="NotSupportedException">Valid, but outside what this decoder implements</exception>
	public static HevcPicture Parse(CodedImageNode image)
	{
		return Parse(image.Config, image.Data);
	}

	public static HevcPicture Parse(HevcConfig config, byte[] sampleData)
	{
		var spsById = new Dictionary<int, Sps>();
		var ppsById = new Dictionary<int, Pps>();
		var sliceNals = new List<(NalHeader Header, Rbsp Rbsp)>();

		foreach ( var nal in config.ParameterSets )
		{
			Collect(nal.Data, spsById, ppsById, null);
		}

		foreach ( var nal in config.SplitNalUnits(sampleData) )
		{
			Collect(nal.Data, spsById, ppsById, sliceNals);
		}

		if ( sliceNals.Count == 0 )
		{
			throw new InvalidDataException("The picture has no slice segments");
		}

		var slices = new List<SliceSegment>();
		SliceHeader? lastIndependent = null;
		foreach ( var (header, rbsp) in sliceNals )
		{
			var parsed = SliceHeader.Parse(rbsp, header, spsById, ppsById, lastIndependent);
			if ( !parsed.DependentSliceSegment )
			{
				lastIndependent = parsed;
			}

			if ( slices.Count == 0 && !parsed.FirstSliceSegmentInPic )
			{
				throw new InvalidDataException("The first slice segment is not first_slice_segment_in_pic");
			}

			if ( slices.Count > 0 && slices[0].Header.PpsId != parsed.PpsId )
			{
				throw new InvalidDataException("Slices of one picture use different PPS");
			}

			slices.Add(new SliceSegment(parsed, rbsp));
		}

		var pps = ppsById[slices[0].Header.PpsId];
		var sps = spsById[pps.SpsId];
		sps.EnsureSupported();
		if ( pps.HasOtherExtensions )
		{
			throw new NotSupportedException("PPS extension tools");
		}

		return new HevcPicture { Sps = sps, Pps = pps, Slices = slices };
	}

	private static void Collect(byte[] nal, Dictionary<int, Sps> spsById,
		Dictionary<int, Pps> ppsById, List<(NalHeader, Rbsp)>? sliceNals)
	{
		var header = NalHeader.Parse(nal);
		if ( header.LayerId != 0 )
		{
			return; // other layers (e.g. multi-view) are not part of the base picture
		}

		switch ( header.Type )
		{
			case NalHeader.Sps:
				var sps = Sps.Parse(Rbsp.FromNal(nal).Data);
				spsById[sps.SpsId] = sps;
				break;
			case NalHeader.Pps:
				var pps = Pps.Parse(Rbsp.FromNal(nal).Data);
				ppsById[pps.PpsId] = pps;
				break;
			default:
				if ( sliceNals != null && header.IsSlice )
				{
					sliceNals.Add(( header, Rbsp.FromNal(nal) ));
				}

				break;
		}
	}
}
