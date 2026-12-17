using System;
using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.rawdecode.Codecs;
using starsky.foundation.rawdecode.Decoders;
using starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

[TestClass]
public sealed class RawFormatsTest
{
	[TestMethod]
	public void Cr2_Unslice_MovesSamplesToSensorPosition()
	{
		// 6 wide, 2 high, two slices of 4 and 2 columns: samples run down slice 0, then slice 1
		ushort[] samples = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
		var (mosaic, width, height) = Cr2Decoder.Unslice(samples, [1, 4, 2]);
		Assert.AreEqual(6, width);
		Assert.AreEqual(2, height);
		// slice 0 holds columns 0..3: rows [1 2 3 4] and [5 6 7 8]; slice 1 columns 4..5
		Assert.AreSequenceEqual(new ushort[] { 1, 2, 3, 4, 9, 10, 5, 6, 7, 8, 11, 12 }, mosaic);
	}

	[TestMethod]
	public void Cr2_Unslice_SizeMismatch_Throws()
	{
		Assert.ThrowsExactly<System.IO.InvalidDataException>(() =>
			Cr2Decoder.Unslice(new ushort[7], [1, 4, 2]));
	}

	[TestMethod]
	public void SonyCipher_IsItsOwnInverse()
	{
		var original = new byte[64];
		for ( var i = 0; i < original.Length; i++ )
		{
			original[i] = ( byte ) ( i * 7 );
		}

		var data = ( byte[] ) original.Clone();
		SonyCipher.Apply(data, 0, data.Length, 0x44332211);
		Assert.AreNotSequenceEqual(original, data);
		SonyCipher.Apply(data, 0, data.Length, 0x44332211);
		Assert.AreSequenceEqual(original, data);
	}

	[TestMethod]
	public void SonyArw2_DecodesEvenThenOddColumns()
	{
		// one row of 32 pixels = two 16 byte groups (even columns, then odd columns)
		var data = new byte[32];
		WriteGroup(data, 0, max: 100, min: 0, imax: 0, imin: 1, deltas: Sequence(10));
		WriteGroup(data, 16, max: 90, min: 5, imax: 2, imin: 3, deltas: Sequence(20));

		var curve = new ushort[0x4001];
		for ( var i = 0; i < curve.Length; i++ )
		{
			curve[i] = ( ushort ) i;
		}

		var row = SonyArw2Decoder.Decode(data, 0, data.Length, 32, 1, curve);
		// even group: pixel 0 = max (100), pixel 1 = min (0), pixel 2 = delta 10 + min
		Assert.AreEqual(100 << 1, row[0]);
		Assert.AreEqual(0, row[2]);
		Assert.AreEqual(10 << 1, row[4]);
		// odd group lands on odd columns: pixel 2 is the max (90), pixel 3 the min (5)
		Assert.AreEqual(( 90 ) << 1, row[5]);
		Assert.AreEqual(5 << 1, row[7]);
		Assert.AreEqual(( 20 + 5 ) << 1, row[1]);
	}

	private static int[] Sequence(int start)
	{
		var values = new int[14];
		for ( var i = 0; i < values.Length; i++ )
		{
			values[i] = start + i;
		}

		return values;
	}

	private static void WriteGroup(byte[] data, int offset, int max, int min, int imax, int imin,
		int[] deltas)
	{
		var word = ( uint ) max | ( ( uint ) min << 11 ) | ( ( uint ) imax << 22 ) | ( ( uint ) imin << 26 );
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, 4), word);
		var bit = 30;
		var next = 0;
		for ( var i = 0; i < 16; i++ )
		{
			if ( i == imax || i == imin )
			{
				continue;
			}

			for ( var b = 0; b < 7; b++, bit++ )
			{
				if ( ( ( deltas[next] >> b ) & 1 ) == 1 )
				{
					data[offset + ( bit >> 3 )] |= ( byte ) ( 1 << ( bit & 7 ) );
				}
			}

			next++;
		}
	}

	[TestMethod]
	public void SonyArw2_BuildCurve_IsMonotonic()
	{
		var curve = SonyArw2Decoder.BuildCurve([4620, 6800, 8000, 9000]);
		for ( var i = 1; i < 4096; i++ )
		{
			Assert.IsGreaterThanOrEqualTo(curve[i - 1], curve[i]);
		}
	}

	private static ushort[] Mosaic(int g1, int g2, int cell1, int cell2)
	{
		// 2x2 pattern repeated; cells: 0 = (0,0), 1 = (0,1), 2 = (1,0), 3 = (1,1)
		var m = new ushort[32 * 32];
		for ( var y = 0; y < 32; y++ )
		{
			for ( var x = 0; x < 32; x++ )
			{
				var cell = ( ( y & 1 ) * 2 ) + ( x & 1 );
				m[( y * 32 ) + x] = ( ushort ) ( cell switch
				{
					0 => g1,
					3 => g2,
					1 => cell1,
					_ => cell2
				} );
			}
		}

		return m;
	}

	[TestMethod]
	public void CfaDetector_GreenOnUsualDiagonal_KeepsAssumption()
	{
		// RGGB: cells 1 and 2 are green and brighter
		var mosaic = Mosaic(g1: 300, g2: 310, cell1: 1000, cell2: 1000);
		var pattern = CfaDetector.Detect(mosaic, 32, 32, [0, 0, 0, 0], [0.5, 1, 0.6]);
		Assert.IsNull(pattern);
	}

	[TestMethod]
	public void CfaDetector_GreenOnOtherDiagonal_FindsGrbgOrGbrg()
	{
		// green at cells 0 and 3; red (gain 2.0) is dim, blue (gain 1.5) is brighter
		var mosaic = Mosaic(g1: 1000, g2: 1000, cell1: 500, cell2: 670);
		var pattern = CfaDetector.Detect(mosaic, 32, 32, [0, 0, 0, 0], [0.5, 1, 1 / 1.5]);
		Assert.IsNotNull(pattern);
		Assert.AreSequenceEqual(new byte[] { 1, 0, 2, 1 }, pattern);
	}

	[TestMethod]
	public void CfaDetector_NoWhiteBalance_ReturnsNull()
	{
		var mosaic = Mosaic(1000, 1000, 500, 670);
		Assert.IsNull(CfaDetector.Detect(mosaic, 32, 32, [0, 0, 0, 0], null));
	}

	[TestMethod]
	public void DetectWhiteLevel_ClippedSpike_UsesSpikeValue()
	{
		var mosaic = new ushort[10000];
		Array.Fill(mosaic, ( ushort ) 15000);
		for ( var i = 0; i < 100; i++ )
		{
			mosaic[i] = 15283;
		}

		Assert.AreEqual(15283, CfaDetector.DetectWhiteLevel(mosaic, 16383, [0, 0, 0, 0]));
	}

	[TestMethod]
	public void DetectWhiteLevel_SingleHotPixel_KeepsNominal()
	{
		var mosaic = new ushort[10000];
		Array.Fill(mosaic, ( ushort ) 5000);
		mosaic[3] = 15283;
		Assert.AreEqual(16383, CfaDetector.DetectWhiteLevel(mosaic, 16383, [0, 0, 0, 0]));
	}

	[TestMethod]
	public void CameraProfiles_UnknownModel_FallsBackToBrand()
	{
		var matrix = CameraProfiles.Find("SONY", "ILCE-9999");
		Assert.IsNotNull(matrix);
		Assert.HasCount(9, matrix);
		for ( var row = 0; row < 3; row++ )
		{
			// white stays white: every row sums to one
			Assert.AreEqual(1.0, matrix[row * 3] + matrix[( row * 3 ) + 1] + matrix[( row * 3 ) + 2],
				1e-3);
		}
	}

	[TestMethod]
	public void CameraProfiles_UnknownBrand_ReturnsNull()
	{
		Assert.IsNull(CameraProfiles.Find("Unknown Maker", "X1"));
	}

	[TestMethod]
	public void CameraProfiles_KeyIgnoresCaseAndPunctuation()
	{
		Assert.AreEqual(CameraProfiles.Key("SONY", "ILCE-6000"),
			CameraProfiles.Key("Sony", "ilce 6000"));
	}

	[TestMethod]
	public void RawDecoder_CorruptCr2Header_Throws()
	{
		var data = new byte[64];
		data[0] = ( byte ) 'I';
		data[1] = ( byte ) 'I';
		data[2] = 42;
		data[8] = ( byte ) 'C';
		data[9] = ( byte ) 'R';
		data[10] = 2;
		Assert.ThrowsExactly<System.IO.InvalidDataException>(() =>
			global::starsky.foundation.rawdecode.RawDecoder.Decode(data));
	}

	[TestMethod]
	public void ToneCurve_EndpointsAndMonotonic()
	{
		Assert.AreEqual(0, ToneCurve.Apply(0), 1e-9);
		Assert.AreEqual(1, ToneCurve.Apply(1), 1e-9);
		Assert.AreEqual(0, ToneCurve.Apply(-0.5), 1e-9);
		Assert.AreEqual(1, ToneCurve.Apply(2), 1e-9);
		var previous = 0.0;
		for ( var i = 1; i <= 1000; i++ )
		{
			var value = ToneCurve.Apply(i / 1000.0);
			Assert.IsGreaterThanOrEqualTo(previous, value, $"not monotonic at {i / 1000.0}");
			previous = value;
		}
	}

	[TestMethod]
	public void ToneCurve_LiftsMidtonesButKeepsDeepShadows()
	{
		Assert.IsGreaterThan(0.18 * 1.5, ToneCurve.Apply(0.18));
		Assert.AreEqual(0.005, ToneCurve.Apply(0.005), 0.002);
	}

	[TestMethod]
	public void Render_ToneCurve_BrightensCompared_ToPlainGamma()
	{
		var mosaic = new ushort[16 * 16];
		Array.Fill(mosaic, ( ushort ) 10000);
		var raw = new global::starsky.foundation.rawdecode.Models.RawImage
		{
			Width = 16,
			Height = 16,
			Mosaic = mosaic,
			CfaPattern = [0, 1, 1, 2],
			BlackLevel = [0, 0, 0, 0],
			WhiteLevel = 65535
		};
		var toned = RawRenderer.Render(raw);
		var plain = RawRenderer.Render(raw, applyToneCurve: false);
		Assert.IsGreaterThan(plain.Pixels[1], toned.Pixels[1]);
		// the same curve on every channel keeps grey neutral
		Assert.AreEqual(toned.Pixels[0], toned.Pixels[1]);
		Assert.AreEqual(toned.Pixels[1], toned.Pixels[2]);
	}

	[TestMethod]
	public void CameraProfiles_FindCfa_PinsCroppedPhaseOfKnownBodies()
	{
		// G10: GBRG frame, cropped at an odd row offset, leaves RGGB
		Assert.AreSequenceEqual(new byte[] { 0, 1, 1, 2 },
			CameraProfiles.FindCfa("Canon", "Canon PowerShot G10")!);
		Assert.IsNull(CameraProfiles.FindCfa("Canon", "Canon EOS Unknown"));
	}
}
