using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>
///     Corrupt input must end in InvalidDataException or NotSupportedException, quickly and
///     without huge allocations: never IndexOutOfRange, Overflow, a hang or an OutOfMemory.
///     The mutations are deterministic (fixed seeds).
/// </summary>
[TestClass]
public sealed class HeifFuzzTest
{
	private static byte[] Mutate(byte[] original, Random rnd, int headerBytes)
	{
		var data = ( byte[] ) original.Clone();
		switch ( rnd.Next(4) )
		{
			case 0:
				return data[..rnd.Next(1, data.Length)];
			case 3:
				for ( var k = 0; k < rnd.Next(1, 4); k++ )
				{
					data[rnd.Next(Math.Min(data.Length, headerBytes))] = ( byte ) rnd.Next(256);
				}

				return data;
			default:
				for ( var k = 0; k < rnd.Next(1, 4); k++ )
				{
					var pos = rnd.Next(data.Length);
					data[pos] = ( byte ) ( rnd.Next(2) == 0 ? data[pos] ^ ( 1 << rnd.Next(8) ) : rnd.Next(256) );
				}

				return data;
		}
	}

	[TestMethod]
	public void CorruptBitstreams_AreRejectedCleanly()
	{
		var rnd = new Random(99);
		var failures = new List<string>();
		var sw = System.Diagnostics.Stopwatch.StartNew();
		foreach ( var (name, _, stream) in HevcReconstructionStreams.All.Concat(HevcLoopFilterStreams.All) )
		{
			var original = stream();
			for ( var n = 0; n < 150; n++ )
			{
				var nals = SyntheticHevc.SplitAnnexB(Mutate(original, rnd, 80));
				if ( nals.Any(x => x.Length > 65000) )
				{
					continue; // the test helper only writes 16 bit NAL lengths
				}

				try
				{
					var picture = HevcPicture.Parse(new HevcConfig(1, 0, 1, 8, 8, 4, []),
						SyntheticHevc.LengthPrefixed(nals));
					HevcFrameDecoder.Decode(picture);
				}
				catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
				{
					// expected
				}
				catch ( Exception e )
				{
					failures.Add($"{name} mutation {n}: {e}");
				}
			}
		}

		Assert.IsEmpty(failures, string.Join("\n", failures));
		Assert.IsLessThan(60_000, sw.ElapsedMilliseconds);
	}

	[TestMethod]
	public void CorruptHeifFiles_AreRejectedCleanly()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		var original = heif.Build();
		Assert.AreEqual(72, HeifDecoder.Decode(original).Width);

		var rnd = new Random(7);
		var failures = new List<string>();
		for ( var n = 0; n < 400; n++ )
		{
			try
			{
				HeifDecoder.Decode(Mutate(original, rnd, 400));
			}
			catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
			{
				// expected
			}
			catch ( Exception e )
			{
				failures.Add($"mutation {n}: {e}");
			}
		}

		Assert.IsEmpty(failures, string.Join("\n", failures));
	}

	[TestMethod]
	public void CancelledDeadline_StopsTheDecode()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		var file = heif.Build();
		using var cts = new System.Threading.CancellationTokenSource();
		cts.Cancel();
		using var deadline = HeifDeadline.Begin(cts.Token);

		Assert.ThrowsExactly<OperationCanceledException>(() => HeifDecoder.Decode(file));
	}
}
