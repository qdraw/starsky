using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;
using global::starsky.foundation.rawdecode.Decoders;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Nikon linearization versions, curves, the split row and the model specific defaults</summary>
[TestClass]
public sealed class NefVariantsTest
{
	// Code counts per length followed by the symbols, as the decoder's own tables
	private static readonly byte[] Lossy12 =
	[
		0, 1, 5, 1, 1, 1, 1, 1, 1, 2, 0, 0, 0, 0, 0, 0,
		5, 4, 3, 6, 2, 7, 1, 0, 8, 9, 11, 10, 12
	];

	private static readonly byte[] Lossy12AfterSplit =
	[
		0, 1, 5, 1, 1, 1, 1, 1, 1, 2, 0, 0, 0, 0, 0, 0,
		0x39, 0x5a, 0x38, 0x27, 0x16, 5, 4, 3, 2, 1, 0, 11, 12, 12
	];

	private static readonly byte[] Lossless14 =
	[
		0, 1, 4, 2, 2, 3, 1, 2, 0, 0, 0, 0, 0, 0, 0, 0,
		7, 6, 8, 5, 9, 4, 10, 3, 11, 12, 2, 0, 1, 13, 14
	];

	private static Dictionary<int, (int length, int code)> Codes(byte[] tree)
	{
		var result = new Dictionary<int, (int, int)>();
		var code = 0;
		var next = 16;
		for ( var length = 1; length <= 16; length++ )
		{
			for ( var i = 0; i < tree[length - 1]; i++ )
			{
				result.TryAdd(next < tree.Length ? tree[next++] : 0, (length, code++));
			}

			code <<= 1;
		}

		return result;
	}

	/// <summary>Differences to the Nikon predictors, coded with the given tables (symbols without shift only)</summary>
	private static byte[] Encode(ushort[] samples, int width, int height, ushort[] vpredStart,
		byte[] tree, byte[]? afterSplit = null, int split = 0)
	{
		var bits = new List<bool>();
		var codes = Codes(tree);
		var vpred = new[,] { { ( int ) vpredStart[0], vpredStart[1] }, { vpredStart[2], vpredStart[3] } };
		var hpred = new int[2];
		for ( var y = 0; y < height; y++ )
		{
			if ( afterSplit != null && y == split )
			{
				codes = Codes(afterSplit);
			}

			for ( var x = 0; x < width; x++ )
			{
				var value = samples[( y * width ) + x];
				var prediction = x < 2 ? vpred[y & 1, x] : hpred[x & 1];
				var diff = value - prediction;
				var length = 0;
				while ( ( 1 << length ) <= Math.Abs(diff) )
				{
					length++;
				}

				var (codeLength, code) = codes[length];
				for ( var i = codeLength - 1; i >= 0; i-- )
				{
					bits.Add(( ( code >> i ) & 1 ) == 1);
				}

				if ( length > 0 )
				{
					var extra = diff > 0 ? diff : diff + ( 1 << length ) - 1;
					for ( var i = length - 1; i >= 0; i-- )
					{
						bits.Add(( ( extra >> i ) & 1 ) == 1);
					}
				}

				if ( x < 2 )
				{
					vpred[y & 1, x] = value;
				}

				hpred[x & 1] = value;
			}
		}

		var bytes = new byte[( bits.Count + 7 ) / 8];
		for ( var i = 0; i < bits.Count; i++ )
		{
			if ( bits[i] )
			{
				bytes[i / 8] |= ( byte ) ( 0x80 >> ( i % 8 ) );
			}
		}

		return bytes;
	}

	private static ushort[] Smooth(int width, int height, int offset = 1000)
	{
		var samples = new ushort[width * height];
		for ( var y = 0; y < height; y++ )
		{
			for ( var x = 0; x < width; x++ )
			{
				samples[( y * width ) + x] = ( ushort ) ( offset + ( x * 3 ) + ( y * 5 ) + ( ( x ^ y ) & 3 ) );
			}
		}

		return samples;
	}

	private static Entry Linearization(byte version0, byte version1, ushort[] vpred, ushort csize,
		ushort[] table, int total = 0, ushort split = 0)
	{
		var bytes = new byte[Math.Max(total, 12 + ( table.Length * 2 ))];
		bytes[0] = version0;
		bytes[1] = version1;
		for ( var i = 0; i < 4; i++ )
		{
			BitConverter.GetBytes(vpred[i]).CopyTo(bytes, 2 + ( i * 2 ));
		}

		BitConverter.GetBytes(csize).CopyTo(bytes, 10);
		for ( var i = 0; i < table.Length; i++ )
		{
			BitConverter.GetBytes(table[i]).CopyTo(bytes, 12 + ( i * 2 ));
		}

		if ( total >= 564 )
		{
			BitConverter.GetBytes(split).CopyTo(bytes, 562);
		}

		return SyntheticNef.Undefined(0x96, bytes);
	}

	private static ushort[] Knots(int count, int step) =>
		Enumerable.Range(0, count).Select(i => ( ushort ) ( i * step )).ToArray();

	private static byte[] Nef(int width, int height, int bits, byte[] strip, string model,
		params Entry[] note) =>
		SyntheticNef.Create(width, height, bits, 34713, strip, "NIKON CORPORATION", model,
			note.ToList());

	[TestMethod]
	public void Lossy_InterpolatedCurve_IsIdentityForEvenKnots()
	{
		ushort[] vpred = [1000, 1003, 1005, 1008];
		var samples = Smooth(16, 8);
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12), "NIKON D90",
			Linearization(0x44, 0x20, vpred, 17, Knots(17, 256), 600));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(4095, raw.WhiteLevel);
	}

	[TestMethod]
	public void Lossy_SplitRow_SwitchesTableAndRaisesTheWhitePoint()
	{
		ushort[] vpred = [1000, 1003, 1005, 1008];
		var samples = Smooth(16, 8);
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12, Lossy12AfterSplit, 3),
			"NIKON D90", Linearization(0x44, 0x20, vpred, 17, Knots(17, 256), 600, 3));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(4127, raw.WhiteLevel);
	}

	[TestMethod]
	public void Lossy_Version0x40_UsesQuarterSpacedKnots()
	{
		// LibRaw divides step and max by four for 0x4440: the curve covers 0..1023
		ushort[] vpred = [500, 503, 505, 508];
		var samples = Smooth(16, 8, 500);
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12), "NIKON D90",
			Linearization(0x44, 0x40, vpred, 17, Knots(17, 64), 600));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(1023, raw.WhiteLevel);
	}

	[TestMethod]
	public void Lossy_Version0x40_SplitRowIsReadAndRaisesTheWhitePoint()
	{
		ushort[] vpred = [500, 503, 505, 508];
		var samples = Smooth(16, 8, 500);
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12, Lossy12AfterSplit, 3),
			"NIKON D90", Linearization(0x44, 0x40, vpred, 17, Knots(17, 64), 600, 3));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(1055, raw.WhiteLevel);
	}

	[TestMethod]
	public void Lossy_OlderTag0x8C_IsUsedWhen0x96IsAbsent()
	{
		ushort[] vpred = [1000, 1003, 1005, 1008];
		var samples = Smooth(16, 8);
		var table = Linearization(0x44, 0x20, vpred, 17, Knots(17, 256), 600);
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12), "NIKON D100",
			SyntheticNef.Undefined(0x8c, table.Payload));
		Assert.AreSequenceEqual(samples, RawDecoder.Decode(file).Mosaic);
	}

	[TestMethod]
	public void Lossy_PlainCurve_MapsTheValues()
	{
		ushort[] vpred = [1000, 1003, 1005, 1008];
		var samples = Smooth(16, 8);
		var table = Enumerable.Range(0, 4096).Select(i => ( ushort ) ( i / 2 )).ToArray();
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12), "NIKON D90",
			Linearization(0x44, 0x30, vpred, 4096, table));
		var raw = RawDecoder.Decode(file);
		Assert.AreEqual(samples[20] / 2, raw.Mosaic[20]);
		Assert.AreEqual(2047, raw.WhiteLevel);
	}

	[TestMethod]
	public void Lossless14Bit_UsesTheLargeTreeAndFullWhite()
	{
		ushort[] vpred = [3000, 3003, 3005, 3008];
		var samples = Smooth(16, 8, 3000);
		var file = Nef(16, 8, 14, Encode(samples, 16, 8, vpred, Lossless14), "NIKON D850",
			Linearization(0x46, 0x30, vpred, 0, []),
			SyntheticNef.Short(0x3d, 1024, 1024, 1024, 1024));
		var raw = RawDecoder.Decode(file);
		Assert.AreSequenceEqual(samples, raw.Mosaic);
		Assert.AreEqual(16383, raw.WhiteLevel);
		Assert.AreEqual(1024, raw.BlackLevel[0]);
	}

	[TestMethod]
	public void BrokenLinearizationTables_Throw()
	{
		ushort[] vpred = [0, 0, 0, 0];
		var strip = new byte[64];
		// unknown version
		Assert.ThrowsExactly<NotSupportedException>(() =>
			RawDecoder.Decode(Nef(16, 8, 12, strip, "NIKON D90",
				Linearization(0x50, 0x20, vpred, 0, []))));
		// table that ends inside its own header
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Nef(16, 8, 12, strip, "NIKON D90",
				SyntheticNef.Undefined(0x96, [0x44, 0x20, 0, 0, 0, 0]))));
		// interpolated curve without the knots it announces
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Nef(16, 8, 12, strip, "NIKON D90",
				Linearization(0x44, 0x20, vpred, 17, Knots(17, 256)))));
		// plain curve longer than the note
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Nef(16, 8, 12, strip, "NIKON D90",
				Linearization(0x44, 0x30, vpred, 4000, Knots(40, 1)))));
	}

	[TestMethod]
	public void UnsupportedStrips_Throw()
	{
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			SyntheticNef.Create(16, 8, 12, 99, new byte[200], "NIKON", "NIKON D90", null)));
		// eight bit High Efficiency data
		ushort[] vpred = [0, 0, 0, 0];
		Assert.ThrowsExactly<NotSupportedException>(() => RawDecoder.Decode(
			Nef(16, 8, 8, new byte[200], "NIKON Z6_3", Linearization(0x44, 0x20, vpred, 0, []))));
	}

	[TestMethod]
	public void StripOutsideFileOrImplausibleSize_Throw()
	{
		var file = SyntheticNef.Create(16, 8, 12, 34713, new byte[200], "NIKON", "NIKON D90", null);
		var outside = ( byte[] ) file.Clone();
		PatchLong(outside, 279, 0x7fffff);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(outside));

		var empty = ( byte[] ) file.Clone();
		PatchLong(empty, 256, 0);
		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(empty));
	}

	private static void PatchLong(byte[] file, ushort tag, uint value)
	{
		for ( var i = 8; i < file.Length - 12; i++ )
		{
			if ( file[i] == ( byte ) tag && file[i + 1] == tag >> 8 && file[i + 2] == 4 &&
				 file[i + 3] == 0 && file[i + 4] == 1 && file[i + 5] == 0 )
			{
				BitConverter.GetBytes(value).CopyTo(file, i + 8);
				return;
			}
		}

		throw new InvalidOperationException("tag not found");
	}

	[TestMethod]
	public void D50_UsesItsMarginsAndDefaultGains()
	{
		var width = 3040;
		var height = 2016;
		var samples = new ushort[width * height];
		var file = SyntheticNef.Create(width, height, 12, 1, SyntheticNef.Pack12(samples), "NIKON",
			"NIKON D50", null);
		var raw = RawDecoder.Decode(file);
		Assert.AreEqual(3039, raw.Width);
		Assert.AreEqual(2014, raw.Height);
		Assert.AreEqual(1 / 2.1016, raw.AsShotNeutral![0], 1e-9);
	}

	[TestMethod]
	public void ColorBalanceVersion0100_GivesTheNeutral()
	{
		var balance = new byte[80];
		"0100"u8.ToArray().CopyTo(balance, 0);
		ushort[] levels = [512, 256, 256, 1024];
		for ( var i = 0; i < 4; i++ )
		{
			BitConverter.GetBytes(levels[i]).CopyTo(balance, 72 + ( i * 2 ));
		}

		var raw = DecodeWithBalance(balance);
		Assert.AreEqual(0.5, raw.AsShotNeutral![0], 1e-9);
		Assert.AreEqual(0.25, raw.AsShotNeutral[2], 1e-9);

		// zero levels, and a different version, give nothing
		var zero = ( byte[] ) balance.Clone();
		Array.Clear(zero, 72, 8);
		Assert.IsNull(DecodeWithBalance(zero).AsShotNeutral);
		var other = ( byte[] ) balance.Clone();
		other[3] = ( byte ) '2';
		Assert.IsNull(DecodeWithBalance(other).AsShotNeutral);
		Assert.IsNull(DecodeWithBalance(new byte[20]).AsShotNeutral);
	}

	private static global::starsky.foundation.rawdecode.Models.RawImage DecodeWithBalance(
		byte[] balance)
	{
		ushort[] vpred = [0, 0, 0, 0];
		var samples = new ushort[16 * 4];
		var file = SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(samples), "NIKON",
			"NIKON D3", [SyntheticNef.Undefined(0x97, balance)]);
		_ = vpred;
		return RawDecoder.Decode(file);
	}

	[TestMethod]
	public void WhiteBalanceWithZeroGain_IsIgnored()
	{
		var samples = new ushort[16 * 4];
		var file = SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(samples), "NIKON",
			"NIKON D3",
			[SyntheticNef.Rationals(0x0c, (0, 256), (384, 256), (256, 256), (256, 256))]);
		Assert.IsNull(RawDecoder.Decode(file).AsShotNeutral);
	}

	[TestMethod]
	public void BlackLevelOfFourteenBitUnits_IsScaledForTwelveBitData()
	{
		var samples = new ushort[16 * 4];
		var file = SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(samples), "NIKON",
			"NIKON D3", [SyntheticNef.Short(0x3d, 400, 400, 400, 400)]);
		Assert.AreEqual(100, RawDecoder.Decode(file).BlackLevel[0]);
	}

	[TestMethod]
	public void NikonFile_WithoutExifOrCfa_StillDecodes()
	{
		var samples = new ushort[16 * 4];
		var file = SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(samples), "NIKON",
			"NIKON D3", null, [0, 1, 1, 3]);
		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 }, RawDecoder.Decode(file).CfaPattern);
	}

	private static byte[] PlainNef(string make = "NIKON", string model = "NIKON D90") =>
		SyntheticNef.Create(16, 4, 12, 1, SyntheticNef.Pack12(new ushort[16 * 4]), make, model, null);

	[TestMethod]
	public void IsNef_NeedsANikonMake()
	{
		Assert.IsTrue(NefDecoder.IsNef(PlainNef()));
		Assert.IsFalse(NefDecoder.IsNef(PlainNef("Canon", "EOS")));

		var noMake = PlainNef();
		SyntheticTiff.RenameTag(noMake, 271);
		Assert.IsFalse(NefDecoder.IsNef(noMake));

		// a header that points at no directory at all
		Assert.IsFalse(NefDecoder.IsNef([( byte ) 'I', ( byte ) 'I', 42, 0, 0, 0, 0, 0]));
	}

	[TestMethod]
	public void Decode_WithoutNames_UsesTheDefaults()
	{
		var file = PlainNef();
		SyntheticTiff.RenameTag(file, 271);
		SyntheticTiff.RenameTag(file, 272);
		var raw = NefDecoder.Decode(file);
		Assert.AreEqual("NIKON", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
	}

	[TestMethod]
	public void Decode_WithoutACfaImage_IsNotSupported()
	{
		var file = PlainNef();
		SyntheticTiff.PatchValue(file, 262, 2);
		Assert.ThrowsExactly<NotSupportedException>(() => NefDecoder.Decode(file));
	}

	[TestMethod]
	public void Decode_CompressedStripAtOffsetZero_Throws()
	{
		var file = SyntheticNef.Create(16, 8, 12, 34713, new byte[200], "NIKON", "NIKON D90", null);
		SyntheticTiff.PatchValue(file, 273, 0);
		Assert.ThrowsExactly<InvalidDataException>(() => NefDecoder.Decode(file));
	}

	[TestMethod]
	public void Linearization_InterpolatedCurveLongerThanTheNote_Throws()
	{
		ushort[] vpred = [0, 0, 0, 0];
		// 4000 knots announced, 40 present
		Assert.ThrowsExactly<InvalidDataException>(() =>
			RawDecoder.Decode(Nef(16, 8, 12, new byte[64], "NIKON D90",
				Linearization(0x44, 0x20, vpred, 4000, Knots(40, 1), 700))));
	}

	[TestMethod]
	public void Linearization_CurveThatStaysFlat_IsTrimmedToItsStart()
	{
		ushort[] vpred = [1000, 1003, 1005, 1008];
		var samples = Smooth(16, 8);
		var flat = new ushort[4096];
		var file = Nef(16, 8, 12, Encode(samples, 16, 8, vpred, Lossy12), "NIKON D90",
			Linearization(0x44, 0x30, vpred, 4096, flat));
		Assert.AreEqual(0, RawDecoder.Decode(file).Mosaic.Max());
	}

	[TestMethod]
	public void Decode_CfaTagWithAnotherLength_FallsBackToTheDefaultPattern()
	{
		var file = PlainNef();
		for ( var i = file.Length - 12; i >= 8; i-- )
		{
			if ( file[i] == 0x8E && file[i + 1] == 0x82 && file[i + 2] == 1 )
			{
				// two values instead of four
				file[i + 4] = 2;
				break;
			}
		}

		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 }, NefDecoder.Decode(file).CfaPattern);
	}
}
