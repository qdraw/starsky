using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Codecs;
using global::starsky.foundation.rawdecode.Decoders;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>Sony ARW and Canon CR2 files built in memory</summary>
[TestClass]
public sealed class SonyCanonSyntheticTest
{
	private static ushort[] Pattern(int width, int height)
	{
		var samples = new ushort[width * height];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( 700 + ( ( ( i / width * 11 ) + ( i % width * 5 ) ) % 300 ) );
		}

		return samples;
	}

	private static ushort[] Crop(ushort[] samples, int width, int left, int top, int w, int h)
	{
		var result = new ushort[w * h];
		for ( var y = 0; y < h; y++ )
		{
			Array.Copy(samples, ( ( top + y ) * width ) + left, result, y * w, w);
		}

		return result;
	}

	private static byte[] Le16(ushort[] samples)
	{
		var bytes = new byte[samples.Length * 2];
		for ( var i = 0; i < samples.Length; i++ )
		{
			BitConverter.GetBytes(samples[i]).CopyTo(bytes, i * 2);
		}

		return bytes;
	}

	#region Sony

	private sealed record ArwOptions(
		int Width,
		int Height,
		ushort Compression = 1,
		ushort Cfa = 32803,
		bool Sr2 = true,
		ushort[]? WhiteBalanceTag = null,
		List<Entry>? Extra = null,
		uint? StripOffset = null,
		Sr2Mode Mode = Sr2Mode.Normal,
		bool PrivateCountEight = false);

	public enum Sr2Mode { Normal, NoKey, ShortLength, ZeroCount, ZeroGains, BadEntries }

	private static byte[] Arw(byte[] strip, ArwOptions o)
	{
		var tiff = new SyntheticTiff();
		var stripOffset = tiff.Append(strip);
		var ifd0 = new List<Entry>
		{
			SyntheticNef.Long(256, (uint) o.Width),
			SyntheticNef.Long(257, (uint) o.Height),
			SyntheticNef.Short(258, 14),
			SyntheticNef.Short(259, o.Compression),
			SyntheticNef.Short(262, o.Cfa),
			SyntheticNef.Ascii(271, "SONY"),
			SyntheticNef.Ascii(272, "ILCE-7"),
			SyntheticNef.Long(273, o.StripOffset ?? (uint) stripOffset),
			SyntheticNef.Long(278, (uint) o.Height),
			SyntheticNef.Long(279, (uint) strip.Length)
		};
		if ( o.Extra != null )
		{
			ifd0.AddRange(o.Extra);
		}

		if ( o.Sr2 )
		{
			ifd0.Add(SyntheticTiff.Pointer(50740, 1, o.PrivateCountEight ? 8u : 4u,
				WriteSr2(tiff, o.WhiteBalanceTag, o.Mode)));
		}

		return tiff.Finish(tiff.WriteIfd(ifd0));
	}

	/// <summary>
	///     The private IFD points at an encrypted block with its own directory. The cipher
	///     is its own inverse, so applying it here is what the camera did.
	/// </summary>
	private static int WriteSr2(SyntheticTiff tiff, ushort[]? whiteBalanceGrbg, Sr2Mode mode)
	{
		var start = tiff.Position;
		var tags = new List<(ushort tag, ushort[] values)>
		{
			( 0x7310, [512, 512, 512, 512] ),
			( 0x787f, [16300] ),
			whiteBalanceGrbg != null
				? ( (ushort) 0x7303, whiteBalanceGrbg )
				: ( (ushort) 0x7313, mode == Sr2Mode.ZeroGains ? new ushort[4] : [2000, 1000, 1000, 1500] ),
			// ignored: not shorts, and a count that is too large
			( 0x7000, new ushort[100] )
		};
		// entries that must be skipped: a LONG, no values, and two that point outside the block
		var bad = mode == Sr2Mode.BadEntries ? 4 : 0;
		var table = 2 + ( ( tags.Count + bad ) * 12 );
		var block = new List<byte>();
		block.AddRange(BitConverter.GetBytes(( ushort ) ( mode == Sr2Mode.ZeroCount ? 0 : tags.Count + bad )));
		var data = new List<byte>();
		foreach ( var (tag, values) in tags )
		{
			block.AddRange(BitConverter.GetBytes(tag));
			block.AddRange(BitConverter.GetBytes(( ushort ) 3));
			block.AddRange(BitConverter.GetBytes(( uint ) values.Length));
			if ( values.Length * 2 <= 4 )
			{
				var inline = new byte[4];
				Buffer.BlockCopy(values, 0, inline, 0, values.Length * 2);
				block.AddRange(inline);
				continue;
			}

			block.AddRange(BitConverter.GetBytes(( uint ) ( start + table + data.Count )));
			foreach ( var v in values )
			{
				data.AddRange(BitConverter.GetBytes(v));
			}
		}

		if ( bad > 0 )
		{
			foreach ( var (tag, type, count, offset) in new (ushort, ushort, uint, uint)[]
					 {
						 ( 0x7002, 4, 2, 0 ), ( 0x7003, 3, 0, 0 ), ( 0x7004, 3, 8, (uint) start + 100000 ),
						 ( 0x7005, 3, 8, 0 )
					 } )
			{
				block.AddRange(BitConverter.GetBytes(tag));
				block.AddRange(BitConverter.GetBytes(type));
				block.AddRange(BitConverter.GetBytes(count));
				block.AddRange(BitConverter.GetBytes(offset));
			}
		}

		block.AddRange(data);
		while ( block.Count % 4 != 0 )
		{
			block.Add(0);
		}

		var bytes = block.ToArray();
		const uint key = 0x12345678;
		SonyCipher.Apply(bytes, 0, bytes.Length, key);
		tiff.Append(bytes);
		var inner = new List<Entry>
		{
			SyntheticNef.Long(0x7200, (uint) start),
			SyntheticNef.Long(0x7201, mode == Sr2Mode.ShortLength ? 4u : (uint) bytes.Length)
		};
		if ( mode != Sr2Mode.NoKey )
		{
			inner.Add(SyntheticNef.Undefined(0x7221, BitConverter.GetBytes(key)));
		}

		return tiff.WriteIfd(inner);
	}

	[TestMethod]
	public void Arw_Uncompressed_ReadsPixelsAndSr2Levels()
	{
		var pixels = Pattern(24, 24);
		var file = Arw(Le16(pixels), new ArwOptions(24, 24));
		Assert.IsTrue(ArwDecoder.IsArw(file));

		var raw = ArwDecoder.Decode(file);
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.AreEqual("SONY", raw.Make);
		Assert.AreEqual(16300, raw.WhiteLevel);
		Assert.AreSequenceEqual(new double[] { 512, 512, 512, 512 }, raw.BlackLevel);
		Assert.AreEqual(0.5, raw.AsShotNeutral![0], 1e-9);
		Assert.AreEqual(1000 / 1500.0, raw.AsShotNeutral[2], 1e-9);
	}

	[TestMethod]
	public void Arw_GrbgWhiteBalance_IsReordered()
	{
		var file = Arw(Le16(Pattern(16, 16)),
			new ArwOptions(16, 16, WhiteBalanceTag: [1000, 2000, 1500, 1000]));
		var raw = ArwDecoder.Decode(file);
		Assert.AreEqual(0.5, raw.AsShotNeutral![0], 1e-9);
		Assert.AreEqual(1000 / 1500.0, raw.AsShotNeutral[2], 1e-9);
	}

	[TestMethod]
	public void Arw_WithoutSr2_FallsBackToNominalLevels()
	{
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(16, 16)), new ArwOptions(16, 16, Sr2: false)));
		Assert.AreEqual(16383, raw.WhiteLevel);
		Assert.IsNull(raw.AsShotNeutral);
		Assert.AreSequenceEqual(new double[4], raw.BlackLevel);
	}

	[TestMethod]
	public void Arw_WideSensorWithoutSr2Black_UsesTheSensorDefault()
	{
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(3900, 2)),
			new ArwOptions(3900, 2, Sr2: false)));
		Assert.AreSequenceEqual(new double[] { 512, 512, 512, 512 }, raw.BlackLevel);
	}

	[TestMethod]
	public void Arw_DefaultCrop_CutsTheActiveArea()
	{
		var pixels = Pattern(24, 24);
		var extra = new List<Entry>
		{
			SyntheticTiff.Rational(50719, 2, 2), SyntheticTiff.Rational(50720, 16, 16)
		};
		var raw = ArwDecoder.Decode(Arw(Le16(pixels), new ArwOptions(24, 24, Extra: extra)));
		Assert.AreEqual(16, raw.Width);
		Assert.AreSequenceEqual(Crop(pixels, 24, 2, 2, 16, 16), raw.Mosaic);
	}

	[TestMethod]
	public void Arw_CropLargerThanTheImage_IsIgnored()
	{
		var extra = new List<Entry>
		{
			SyntheticTiff.Rational(50719, 2, 2), SyntheticTiff.Rational(50720, 40, 40)
		};
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(24, 24)),
			new ArwOptions(24, 24, Extra: extra)));
		Assert.AreEqual(24, raw.Width);
	}

	[TestMethod]
	[DataRow(0, 0, 0, 16)]
	[DataRow(0, 0, 16, 0)]
	[DataRow(10, 0, 16, 16)]
	[DataRow(0, 10, 16, 16)]
	public void Arw_InvalidCrop_IsIgnored(int x, int y, int w, int h)
	{
		var extra = new List<Entry>
		{
			SyntheticTiff.Rational(50719, (uint) x, (uint) y), SyntheticTiff.Rational(50720, (uint) w, (uint) h)
		};
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(24, 24)), new ArwOptions(24, 24, Extra: extra)));
		Assert.AreEqual(24, raw.Width);
	}

	[TestMethod]
	public void Arw_WithoutMake_IsNotRecognised()
	{
		var tiff = new SyntheticTiff();
		var bytes = tiff.Finish(tiff.WriteIfd([SyntheticNef.Long(256, 4)]));
		Assert.IsFalse(ArwDecoder.IsArw(bytes));
	}

	[TestMethod]
	public void Arw2_ZeroBlocks_DecodeThroughTheToneCurve()
	{
		var curve = SyntheticNef.Short(0x7010, 0, 4000, 8000, 12000, 16000, 16383, 16383, 16383,
			16383);
		var file = Arw(new byte[32 * 2], new ArwOptions(32, 2, 32767, Extra: [curve]));
		var raw = ArwDecoder.Decode(file);
		Assert.AreEqual(32, raw.Width);
		Assert.HasCount(64, raw.Mosaic);
	}

	[TestMethod]
	public void Arw2_WithoutCurve_Throws()
	{
		var file = Arw(new byte[64], new ArwOptions(32, 2, 32767));
		Assert.ThrowsExactly<InvalidDataException>(() => ArwDecoder.Decode(file));
	}

	[TestMethod]
	public void Arw_SixteenBitLosslessVariant_IsReadAsWords()
	{
		var pixels = Pattern(16, 16);
		var raw = ArwDecoder.Decode(Arw(Le16(pixels), new ArwOptions(16, 16, 32767)));
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
	}

	[TestMethod]
	public void Arw_BrokenFiles_Throw()
	{
		var strip = Le16(Pattern(16, 16));
		// unknown compression
		Assert.ThrowsExactly<NotSupportedException>(() =>
			ArwDecoder.Decode(Arw(strip, new ArwOptions(16, 16, 99))));
		// no CFA image
		Assert.ThrowsExactly<NotSupportedException>(() =>
			ArwDecoder.Decode(Arw(strip, new ArwOptions(16, 16, Cfa: 2))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(Arw(strip, new ArwOptions(0, 16))));
		// a strip outside the file
		Assert.ThrowsExactly<InvalidDataException>(() =>
			ArwDecoder.Decode(Arw(strip, new ArwOptions(16, 16, StripOffset: 100000))));
		Assert.IsFalse(ArwDecoder.IsArw(new byte[10]));
	}

	[TestMethod]
	public void Arw_CorruptSr2Block_StillDecodes()
	{
		// the private pointer leads into the strip, which is not a valid IFD
		var strip = Le16(Pattern(16, 16));
		var extra = new List<Entry> { SyntheticTiff.Pointer(50740, 1, 4, 8) };
		var raw = ArwDecoder.Decode(Arw(strip, new ArwOptions(16, 16, Sr2: false, Extra: extra)));
		Assert.IsNull(raw.AsShotNeutral);
	}


	[TestMethod]
	public void Arw_LosslessJpegStrip_IsDecoded()
	{
		var samples = new ushort[16 * 16];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = ( ushort ) ( 1000 + ( ( i * 13 ) % 800 ) );
		}

		var jpeg = SyntheticDng.LosslessJpeg(samples, 16, 16, 12, false);
		var raw = ArwDecoder.Decode(Arw(jpeg, new ArwOptions(16, 16, 7)));
		Assert.AreSequenceEqual(samples, raw.Mosaic);
	}

	[TestMethod]
	public void Arw2_StripOutsideFile_Throws()
	{
		var curve = SyntheticNef.Short(0x7010, 0, 4000, 8000, 12000);
		var file = Arw(new byte[64], new ArwOptions(32, 2, 32767, Extra: [curve], StripOffset: 100000));
		Assert.ThrowsExactly<InvalidDataException>(() => ArwDecoder.Decode(file));
	}

	[TestMethod]
	[DataRow(Sr2Mode.NoKey)]
	[DataRow(Sr2Mode.ShortLength)]
	[DataRow(Sr2Mode.ZeroCount)]
	public void Arw_UnusableSr2Block_FallsBackToNominalLevels(Sr2Mode mode)
	{
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(16, 16)), new ArwOptions(16, 16, Mode: mode)));
		Assert.AreEqual(16, raw.Width);
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Arw_ZeroWhiteBalanceGains_GiveNoNeutral()
	{
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(16, 16)),
			new ArwOptions(16, 16, Mode: Sr2Mode.ZeroGains)));
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Arw_PrivateDataPointerOfOtherSize_IsFollowed()
	{
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(16, 16)),
			new ArwOptions(16, 16, PrivateCountEight: true)));
		Assert.IsNotNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Arw_FileWithoutMake_IsNotArw()
	{
		var tiff = new SyntheticTiff();
		Assert.IsFalse(ArwDecoder.IsArw(tiff.Finish(tiff.WriteIfd([SyntheticNef.Long(256, 16)]))));
	}

	#endregion

	#region Canon

	private sealed class BitSink
	{
		private readonly List<byte> _bytes = [];
		private int _acc;
		private int _count;

		public void Write(int value, int length)
		{
			for ( var i = length - 1; i >= 0; i-- )
			{
				_acc = ( _acc << 1 ) | ( ( value >> i ) & 1 );
				if ( ++_count == 8 )
				{
					Emit();
				}
			}
		}

		private void Emit()
		{
			_bytes.Add(( byte ) _acc);
			if ( _acc == 0xFF )
			{
				_bytes.Add(0);
			}

			_acc = 0;
			_count = 0;
		}

		public byte[] Finish()
		{
			while ( _count != 0 )
			{
				Write(1, 1);
			}

			return _bytes.ToArray();
		}
	}

	/// <summary>Lossless JPEG (SOF3, predictor 1) with interleaved components, 4 bit code lengths</summary>
	internal static byte[] LosslessJpeg(ushort[] samples, int mcuWidth, int height, int components,
		int precision)
	{
		using var ms = new MemoryStream();
		ms.Write([0xFF, 0xD8]);
		var counts = new byte[16];
		counts[3] = 13;
		ms.Write([0xFF, 0xC4, 0, 2 + 1 + 16 + 13, 0x00]);
		ms.Write(counts);
		for ( byte s = 0; s <= 12; s++ )
		{
			ms.WriteByte(s);
		}

		ms.Write([0xFF, 0xC3, 0, (byte) ( 8 + ( 3 * components ) ), (byte) precision,
			(byte) ( height >> 8 ), (byte) height, (byte) ( mcuWidth >> 8 ), (byte) mcuWidth,
			(byte) components]);
		for ( var c = 1; c <= components; c++ )
		{
			ms.Write([( byte ) c, 0x11, 0]);
		}

		ms.Write([0xFF, 0xDA, 0, ( byte ) ( 6 + ( 2 * components ) ), ( byte ) components]);
		for ( var c = 1; c <= components; c++ )
		{
			ms.Write([( byte ) c, 0x00]);
		}

		ms.Write([1, 0, 0]);

		var sink = new BitSink();
		var rowSamples = mcuWidth * components;
		for ( var m = 0; m < samples.Length; m++ )
		{
			var y = m / rowSamples;
			var x = m % rowSamples / components;
			int prediction;
			if ( m < components )
			{
				prediction = 1 << ( precision - 1 );
			}
			else if ( y == 0 || x > 0 )
			{
				prediction = samples[m - components];
			}
			else
			{
				prediction = samples[m - rowSamples];
			}

			var diff = samples[m] - prediction;
			var category = 0;
			while ( ( 1 << category ) <= Math.Abs(diff) )
			{
				category++;
			}

			sink.Write(category, 4);
			if ( category > 0 )
			{
				sink.Write(diff < 0 ? diff + ( ( 1 << category ) - 1 ) : diff, category);
			}
		}

		ms.Write(sink.Finish());
		ms.Write([0xFF, 0xD9]);
		return ms.ToArray();
	}

	private sealed record CrwOptions(
		int Components = 2,
		List<Entry>? Maker = null,
		List<Entry>? Ifd0 = null,
		bool Jpeg = true,
		uint? StripOffset = null,
		bool OmitNames = false,
		ushort Orientation = 3,
		bool ExifWithoutNote = false,
		bool BadExif = false);

	private static byte[] Cr2(ushort[] samples, int mcuWidth, int height, CrwOptions o)
	{
		var tiff = new SyntheticTiff();
		tiff.Append([( byte ) 'C', ( byte ) 'R', 2, 0, 0, 0, 0, 0]);
		var jpeg = o.Jpeg
			? LosslessJpeg(samples, mcuWidth, height, o.Components, 12)
			: new byte[64];
		var stripOffset = tiff.Append(jpeg);
		// the raw IFD is recognised by looking for a frame header within 600 bytes
		tiff.Append(new byte[700]);

		var ifd0 = new List<Entry>
		{
			SyntheticNef.Short(274, o.Orientation),
			SyntheticNef.Long(273, o.StripOffset ?? (uint) stripOffset),
			SyntheticNef.Long(279, (uint) jpeg.Length)
		};
		if ( !o.OmitNames )
		{
			ifd0.Add(SyntheticNef.Ascii(271, "Canon"));
			ifd0.Add(SyntheticNef.Ascii(272, "Canon EOS UNKNOWN"));
		}

		if ( o.BadExif )
		{
			ifd0.Add(SyntheticTiff.Pointer(34665, 4, 1, 0x7ffffff0));
		}

		if ( o.ExifWithoutNote )
		{
			ifd0.Add(SyntheticTiff.Pointer(34665, 4, 1, tiff.WriteIfd([SyntheticNef.Short(41728, 1)])));
		}
		if ( o.Ifd0 != null )
		{
			ifd0.AddRange(o.Ifd0);
		}

		if ( o.Maker != null )
		{
			var makerOffset = tiff.WriteIfd(o.Maker);
			var exif = tiff.WriteIfd(
			[
				SyntheticTiff.Pointer(37500, 7, (uint) SyntheticTiff.IfdLength(o.Maker), makerOffset)
			]);
			ifd0.Add(SyntheticTiff.Pointer(34665, 4, 1, exif));
		}

		return tiff.Finish(tiff.WriteIfd(ifd0));
	}

	private static byte[] ShortBytes(ushort[] values)
	{
		var bytes = new byte[values.Length * 2];
		Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
		return bytes;
	}

	[TestMethod]
	public void Cr2_SensorInfo_CropsToActiveAreaAndMeasuresBlack()
	{
		var pixels = Pattern(32, 24);
		var maker = new List<Entry> { SyntheticNef.Short(0xE0, 0, 32, 24, 0, 0, 12, 4, 31, 23) };
		var file = Cr2(pixels, 16, 24, new CrwOptions(Maker: maker));
		Assert.IsTrue(Cr2Decoder.IsCr2(file));

		var raw = Cr2Decoder.Decode(file);
		Assert.AreEqual(20, raw.Width);
		Assert.AreEqual(20, raw.Height);
		Assert.AreSequenceEqual(Crop(pixels, 32, 12, 4, 20, 20), raw.Mosaic);
		Assert.HasCount(4, raw.BlackLevel);
		Assert.IsGreaterThan(0, raw.BlackLevel[0]);
		Assert.AreEqual(3, raw.Orientation);
		Assert.AreEqual("Canon", raw.Make);
	}

	[TestMethod]
	public void Cr2_SensorInfoThatDoesNotFit_IsIgnored()
	{
		var pixels = Pattern(32, 24);
		var maker = new List<Entry> { SyntheticNef.Short(0xE0, 0, 99, 24, 0, 0, 12, 4, 31, 23) };
		var raw = Cr2Decoder.Decode(Cr2(pixels, 16, 24, new CrwOptions(Maker: maker)));
		Assert.AreEqual(32, raw.Width);
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
	}

	[TestMethod]
	public void Cr2_FourComponentsAndColorData_ReadsWhiteBalance()
	{
		var pixels = Pattern(32, 16);
		var colour = new ushort[582];
		(colour[25], colour[26], colour[27], colour[28]) = (2000, 1000, 1000, 1500);
		var maker = new List<Entry> { new(0x4001, 3, 582, ShortBytes(colour)) };
		var raw = Cr2Decoder.Decode(Cr2(pixels, 8, 16, new CrwOptions(4, maker)));
		Assert.AreSequenceEqual(pixels, raw.Mosaic);
		Assert.AreEqual(0.5, raw.AsShotNeutral![0], 1e-9);
		Assert.AreEqual(1000 / 1500.0, raw.AsShotNeutral[2], 1e-9);
	}

	[TestMethod]
	public void Cr2_ColorDataAsBytes_ReadsBlackAndWhiteBalance()
	{
		var words = new ushort[2560];
		(words[264], words[265], words[266], words[267]) = (128, 129, 130, 131);
		(words[71], words[72], words[73], words[74]) = (2000, 1024, 1024, 1500);
		var maker = new List<Entry> { SyntheticNef.Undefined(0x4001, ShortBytes(words)) };
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16, new CrwOptions(Maker: maker)));
		Assert.AreSequenceEqual(new double[] { 128, 129, 130, 131 }, raw.BlackLevel);
		Assert.AreEqual(1024 / 2000.0, raw.AsShotNeutral![0], 1e-9);
	}

	[TestMethod]
	public void Cr2_ColorDataWithUnknownLayoutOrBlack_IsIgnored()
	{
		var words = new ushort[2560];
		words[264] = 5000; // not a plausible black level
		var maker = new List<Entry> { SyntheticNef.Undefined(0x4001, ShortBytes(words)) };
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16, new CrwOptions(Maker: maker)));
		Assert.AreEqual(0, raw.BlackLevel[0]);

		maker = [new Entry(0x4001, 3, 100, ShortBytes(new ushort[100]))];
		raw = Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16, new CrwOptions(Maker: maker)));
		Assert.IsNull(raw.AsShotNeutral);
	}

	[TestMethod]
	public void Cr2_Slices_AreMovedBackToTheirSensorColumns()
	{
		var sensor = Pattern(16, 16);
		var sliced = new ushort[sensor.Length];
		var n = 0;
		for ( var slice = 0; slice < 2; slice++ )
		{
			for ( var y = 0; y < 16; y++ )
			{
				for ( var x = 0; x < 8; x++ )
				{
					sliced[n++] = sensor[( y * 16 ) + ( slice * 8 ) + x];
				}
			}
		}

		var slices = new Entry(0xC640, 4, 3, new byte[12]);
		BitConverter.GetBytes(1u).CopyTo(slices.Payload, 0);
		BitConverter.GetBytes(8u).CopyTo(slices.Payload, 4);
		BitConverter.GetBytes(8u).CopyTo(slices.Payload, 8);
		var raw = Cr2Decoder.Decode(Cr2(sliced, 8, 16, new CrwOptions(Ifd0: [slices])));
		Assert.AreSequenceEqual(sensor, raw.Mosaic);
	}

	[TestMethod]
	public void Cr2_BrokenFiles_Throw()
	{
		var pixels = Pattern(32, 16);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			Cr2Decoder.Decode(Cr2(Pattern(24, 16), 8, 16, new CrwOptions(3))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Cr2Decoder.Decode(Cr2(pixels, 16, 16, new CrwOptions(Jpeg: false))));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Cr2Decoder.Decode(Cr2(pixels, 16, 16, new CrwOptions(StripOffset: 100000))));
		Assert.IsFalse(Cr2Decoder.IsCr2(new byte[8]));
	}


	[TestMethod]
	public void Cr2_StripLongerThanTheFile_Throws()
	{
		var file = Cr2(Pattern(32, 16), 16, 16, new CrwOptions());
		SyntheticTiff.PatchValue(file, 279, 0x7ffffff);
		Assert.ThrowsExactly<InvalidDataException>(() => Cr2Decoder.Decode(file));
	}

	[TestMethod]
	public void Cr2_WithoutNamesOrValidOrientation_UsesDefaults()
	{
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16,
			new CrwOptions(OmitNames: true, Orientation: 9)));
		Assert.AreEqual("Canon", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
		Assert.AreEqual(1, raw.Orientation);
	}

	[TestMethod]
	public void Cr2_ExifThatCannotBeReadOrHasNoNote_IsIgnored()
	{
		Assert.AreEqual(32, Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16,
			new CrwOptions(BadExif: true))).Width);
		Assert.AreEqual(32, Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16,
			new CrwOptions(ExifWithoutNote: true))).Width);
	}

	[TestMethod]
	public void Cr2_BlackMeasuredAboveTheActiveArea_WhenThereIsNoLeftBorder()
	{
		var maker = new List<Entry> { SyntheticNef.Short(0xE0, 0, 32, 24, 0, 0, 2, 14, 31, 23) };
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 24), 16, 24, new CrwOptions(Maker: maker)));
		Assert.AreEqual(30, raw.Width);
		Assert.AreEqual(10, raw.Height);
	}

	[TestMethod]
	public void Cr2_EosOneDMarkIIColorData_ReadsTheGainsAtIndex34()
	{
		var colour = new ushort[653];
		(colour[34], colour[35], colour[36], colour[37]) = (2000, 1000, 1000, 1500);
		var maker = new List<Entry> { new(0x4001, 3, 653, ShortBytes(colour)) };
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16, new CrwOptions(Maker: maker)));
		Assert.AreEqual(0.5, raw.AsShotNeutral![0], 1e-9);
	}

	[TestMethod]
	[DataRow(674)]
	[DataRow(692)]
	[DataRow(702)]
	[DataRow(796)]
	[DataRow(1227)]
	[DataRow(1251)]
	[DataRow(1273)]
	[DataRow(1312)]
	[DataRow(1338)]
	[DataRow(1346)]
	[DataRow(1353)]
	[DataRow(1506)]
	[DataRow(1560)]
	[DataRow(1602)]
	[DataRow(1250)]
	[DataRow(1313)]
	[DataRow(1316)]
	[DataRow(1337)]
	[DataRow(1592)]
	public void Cr2_ColorDataLayouts_ReadTheGainsAtTheirIndex(int count)
	{
		var colour = new ushort[count];
		(colour[63], colour[64], colour[65], colour[66]) = (2000, 1000, 1000, 1500);
		var maker = new List<Entry> { new(0x4001, 3, ( uint ) count, ShortBytes(colour)) };
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16, new CrwOptions(Maker: maker)));
		Assert.AreEqual(0.5, raw.AsShotNeutral![0], 1e-9);
	}

	[TestMethod]
	public void Cr2_ZeroGains_GiveNoNeutral()
	{
		var maker = new List<Entry> { new(0x4001, 3, 582, ShortBytes(new ushort[582])) };
		Assert.IsNull(Cr2Decoder.Decode(Cr2(Pattern(32, 16), 16, 16, new CrwOptions(Maker: maker))).AsShotNeutral);
	}

	#endregion

	[TestMethod]
	public void Arw_WithoutMakeOrModel_UsesTheDefaults()
	{
		var file = Arw(Le16(Pattern(24, 24)), new ArwOptions(24, 24));
		SyntheticTiff.RenameTag(file, 271);
		SyntheticTiff.RenameTag(file, 272);
		var raw = ArwDecoder.Decode(file);
		Assert.AreEqual("SONY", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
	}

	[TestMethod]
	[DataRow(0L)]
	[DataRow(4000000000L)]
	public void Arw2_StripOutsideTheFile_Throws(long offset)
	{
		// the curve is needed, or the strip is never looked at
		var curve = SyntheticNef.Short(0x7010, 0, 4000, 8000, 12000);
		var file = Arw(new byte[32 * 2],
			new ArwOptions(32, 2, 32767, Extra: [curve], StripOffset: ( uint ) offset));
		Assert.ThrowsExactly<InvalidDataException>(() => ArwDecoder.Decode(file));
	}

	[TestMethod]
	public void Arw_CropWithOneTagOrTheWrongNumberOfValues_IsIgnored()
	{
		List<Entry>[] variants =
		[
			[SyntheticTiff.Rational(50719, 2, 2)],
			[SyntheticTiff.Rational(50720, 16, 16)],
			[SyntheticTiff.Rational(50719, 2, 2, 2), SyntheticTiff.Rational(50720, 16, 16)],
			[SyntheticTiff.Rational(50719, 2, 2), SyntheticTiff.Rational(50720, 16, 16, 16)]
		];
		foreach ( var extra in variants )
		{
			var raw = ArwDecoder.Decode(Arw(Le16(Pattern(24, 24)),
				new ArwOptions(24, 24, Extra: extra)));
			Assert.AreEqual(24, raw.Width);
		}
	}

	[TestMethod]
	public void Arw_Sr2EntriesThatCannotBeRead_AreSkipped()
	{
		var raw = ArwDecoder.Decode(Arw(Le16(Pattern(24, 24)),
			new ArwOptions(24, 24, Mode: Sr2Mode.BadEntries)));
		Assert.IsNotNull(raw.AsShotNeutral);
		Assert.AreEqual(24, raw.Width);
	}

	[TestMethod]
	[DataRow(32, 24, 12, 4, 32, 23)]
	[DataRow(32, 24, 12, 4, 31, 24)]
	[DataRow(32, 24, 31, 4, 31, 23)]
	[DataRow(32, 24, 12, 23, 31, 23)]
	[DataRow(32, 99, 12, 4, 31, 23)]
	public void Cr2_SensorInfoThatDoesNotDescribeTheScan_IsIgnored(int w, int h, int l, int t, int r, int b)
	{
		var maker = new List<Entry>
		{
			SyntheticNef.Short(0xE0, 0, (ushort) w, (ushort) h, 0, 0, (ushort) l, (ushort) t,
				(ushort) r, (ushort) b)
		};
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 24), 16, 24, new CrwOptions(Maker: maker)));
		Assert.AreEqual(32, raw.Width);
		Assert.AreEqual(24, raw.Height);
	}

	[TestMethod]
	public void Cr2_ActiveAreaWithoutBlackBorder_KeepsTheLevelOfTheFile()
	{
		var maker = new List<Entry> { SyntheticNef.Short(0xE0, 0, 32, 24, 0, 0, 0, 4, 31, 23) };
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 24), 16, 24, new CrwOptions(Maker: maker)));
		Assert.AreEqual(32, raw.Width);
		Assert.AreEqual(20, raw.Height);
	}

	[TestMethod]
	public void Cr2_WithoutNames_UsesTheDefaults()
	{
		var raw = Cr2Decoder.Decode(Cr2(Pattern(32, 24), 16, 24, new CrwOptions(OmitNames: true)));
		Assert.AreEqual("Canon", raw.Make);
		Assert.AreEqual(string.Empty, raw.Model);
	}

	[TestMethod]
	[DataRow(0L)]
	[DataRow(2000000000L)]
	public void Cr2_StripLengthThatDoesNotFit_Throws(long length)
	{
		var file = Cr2(Pattern(32, 24), 16, 24, new CrwOptions());
		SyntheticTiff.PatchValue(file, 279, ( uint ) length);
		Assert.ThrowsExactly<InvalidDataException>(() => Cr2Decoder.Decode(file));
	}

	[TestMethod]
	public void Cr2_WithoutAStripLength_HasNoRawIfd()
	{
		var file = Cr2(Pattern(32, 24), 16, 24, new CrwOptions());
		SyntheticTiff.RenameTag(file, 279);
		Assert.ThrowsExactly<InvalidDataException>(() => Cr2Decoder.Decode(file));
	}

	[TestMethod]
	public void Cr2_StripTooCloseToTheEnd_HasNoRawIfd()
	{
		var file = Cr2(Pattern(32, 24), 16, 24, new CrwOptions());
		SyntheticTiff.PatchValue(file, 273, ( uint ) file.Length - 100);
		Assert.ThrowsExactly<InvalidDataException>(() => Cr2Decoder.Decode(file));
	}

	[TestMethod]
	public void Cr2_WithoutALosslessFrameHeader_HasNoRawIfd()
	{
		var file = Cr2(Pattern(32, 24), 16, 24, new CrwOptions());
		var sof = System.Array.FindIndex(file, 8, i => i == 0xC3);
		while ( file[sof - 1] != 0xFF )
		{
			sof = System.Array.FindIndex(file, sof + 1, i => i == 0xC3);
		}

		file[sof] = 0xC0;
		Assert.ThrowsExactly<InvalidDataException>(() => Cr2Decoder.Decode(file));
	}

	[TestMethod]
	[DataRow(65, 4, 4)]
	[DataRow(1, 0, 4)]
	[DataRow(1, 4, 0)]
	[DataRow(1, 5, 5)]
	public void Cr2_SliceDescriptionThatDoesNotFit_Throws(int full, int width, int last)
	{
		var slices = SyntheticNef.Short(0xC640, ( ushort ) full, ( ushort ) width, ( ushort ) last);
		var file = Cr2(Pattern(32, 24), 16, 24, new CrwOptions(Ifd0: [slices]));
		Assert.ThrowsExactly<InvalidDataException>(() => Cr2Decoder.Decode(file));
	}

	[TestMethod]
	[DataRow(0xFFFFFFFFu, 4u, 4u)]
	[DataRow(1u, 0xFFFFFFFFu, 0xFFFFFFFFu)]
	[DataRow(0u, 4u, 4u)]
	public void Cr2_SliceValuesBeyondIntRange_ThrowInvalidData(uint full, uint width, uint last)
	{
		Assert.ThrowsExactly<InvalidDataException>(() =>
			Cr2Decoder.Unslice(new ushort[32 * 24], [full, width, last]));
	}
}
