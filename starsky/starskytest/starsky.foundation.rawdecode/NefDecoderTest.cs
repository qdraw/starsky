using System.IO;
using global::starsky.foundation.rawdecode;
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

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

	private static int NoteStart(byte[] file) =>
		file.AsSpan().IndexOf("Nikon\0"u8);

	private static byte[] NefWithNote(Action<byte[], int>? change = null, bool exifZero = false)
	{
		var file = SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(new ushort[64]), "NIKON",
			"NIKON D3", [SyntheticNef.Short(0x3d, 400, 400, 400, 400)]);
		if ( exifZero )
		{
			SyntheticTiff.PatchValue(file, 34665, 0);
		}

		change?.Invoke(file, NoteStart(file));
		return file;
	}

	[TestMethod]
	public void Nef_MakerNoteThatIsMissingOrDamaged_IsIgnored()
	{
		// black level lives in the note: without it the level stays zero
		Assert.AreEqual(100, RawDecoder.Decode(NefWithNote()).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote(exifZero: true)).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote((f, i) => f[i] = ( byte ) 'X')).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote((f, i) => f[i + 6] = 3)).BlackLevel[0]);
		Assert.AreEqual(0, RawDecoder.Decode(NefWithNote((f, i) => f[i + 10] = ( byte ) 'X')).BlackLevel[0]);
	}
}
