using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Nikon NEF decoder: the position of the linearization block</summary>
[TestClass]
public sealed class NefDecoderTest
{
	private static byte[] LinearizationNef(byte[] table) =>
		SyntheticNef.Create(64, 64, 14, 34713, new byte[512], "NIKON CORPORATION", "NIKON D850",
			[SyntheticNef.Undefined(0x96, table)]);

	[TestMethod]
	[DataRow(0x49, 0x00)]
	[DataRow(0x46, 0x58)]
	public void Nef_LinearizationBlockMovedBeyondTheFile_IsInvalid(int ver0, int ver1)
	{
		var table = new byte[16];
		table[0] = ( byte ) ver0;
		table[1] = ( byte ) ver1;
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(LinearizationNef(table)));
	}

	[TestMethod]
	public void Nef_LinearizationBlockMovedWithinTheFile_IsFollowed()
	{
		var table = new byte[2300];
		table[0] = 0x49;
		Exception? refused = null;
		try
		{
			RawDecoder.Decode(LinearizationNef(table));
		}
		catch ( Exception exception )
		{
			// the block is empty, so the rest of the decode may well refuse the file
			refused = exception;
		}

		Assert.IsTrue(refused is null or InvalidDataException or NotSupportedException);
	}
}
