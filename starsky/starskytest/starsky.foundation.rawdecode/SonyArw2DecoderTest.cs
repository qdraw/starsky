using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Codecs;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Sony ARW2 compressed rows</summary>
[TestClass]
public sealed class SonyArw2DecoderTest
{
	[TestMethod]
	public void Arw2_WidthOfThirtyOneModuloThirtyTwo_StaysInsideTheRow()
	{
		var data = new byte[63 * 2];
		var curve = new ushort[4096];
		var result = SonyArw2Decoder.Decode(data, 0, data.Length, 63, 2, curve);
		Assert.HasCount(126, result);
	}

	[TestMethod]
	public void SonyArw2_LargeSpread_UsesAShiftedDelta()
	{
		var data = new byte[32];
		var word = 2000u | ( 0u << 11 ) | ( 0u << 22 ) | ( 1u << 26 );
		BitConverter.GetBytes(word).CopyTo(data, 0);
		BitConverter.GetBytes(word).CopyTo(data, 16);
		var curve = new ushort[0x4001];
		for ( var i = 0; i < curve.Length; i++ )
		{
			curve[i] = ( ushort ) i;
		}

		Assert.HasCount(32, SonyArw2Decoder.Decode(data, 0, 32, 32, 1, curve));
		Assert.ThrowsExactly<InvalidDataException>(() => SonyArw2Decoder.Decode(data, 0, 10, 32, 1, curve));
		Assert.ThrowsExactly<InvalidDataException>(() => SonyArw2Decoder.Decode(data, 0, 32, 32, 1, new ushort[100]));
	}
}
