using System;
using starsky.foundation.rawdecode.Models;

namespace starsky.foundation.rawdecode;

/// <summary>
///     One RAW container format. Implementations parse the container, unpack the sensor data
///     and return it as a <see cref="RawImage" />; everything after that is shared.
/// </summary>
internal interface IRawDecoder
{
	string Name { get; }

	/// <summary>Cheap check on the file header, must not throw for unrelated files</summary>
	bool CanDecode(byte[] data);

	RawImage Decode(byte[] data);
}

internal sealed class RawDecoderAdapter(
	string name,
	Func<byte[], bool> canDecode,
	Func<byte[], RawImage> decode) : IRawDecoder
{
	public string Name => name;
	public bool CanDecode(byte[] data) => canDecode(data);
	public RawImage Decode(byte[] data) => decode(data);
}
