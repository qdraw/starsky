using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>
///     Corrupt or hostile RAW files must end in InvalidDataException or NotSupportedException,
///     quickly and without a huge allocation. The mutations are deterministic (fixed seeds).
/// </summary>
[TestClass]
public sealed class RawFuzzTest
{
	private static ushort[] Samples(int count) =>
		[.. new ushort[count].Select((_, i) => (ushort) ( ( i * 37 ) % 4000 ))];

	private static byte[] Mutate(byte[] original, Random rnd)
	{
		var data = (byte[]) original.Clone();
		if ( rnd.Next(4) == 0 )
		{
			return data[..rnd.Next(1, data.Length)];
		}

		for ( var k = 0; k < rnd.Next(1, 5); k++ )
		{
			// half of the flips are in the headers, where sizes and offsets live
			var pos = rnd.Next(rnd.Next(2) == 0 ? Math.Min(data.Length, 512) : data.Length);
			data[pos] = (byte) ( rnd.Next(2) == 0 ? data[pos] ^ ( 1 << rnd.Next(8) ) : rnd.Next(256) );
		}

		return data;
	}

	private static List<(string Name, byte[] File)> Originals() =>
	[
		( "dng16", SyntheticDng.Uncompressed16(Samples(16 * 16), 16, 16) ),
		( "dng12", SyntheticDng.Uncompressed12(Samples(16 * 16), 16, 16) ),
		( "dngLossless", SyntheticDng.LosslessJpeg(Samples(16 * 16), 16, 16, 12) ),
		( "raf16", SyntheticRaf.Create(16, 16, 14, SyntheticRaf.Words(Samples(16 * 16)), "X70") ),
		( "nef12", SyntheticNef.Create(16, 16, 12, 1, SyntheticNef.Pack12(Samples(16 * 16)), "NIKON CORPORATION", "NIKON D3", null) ),
		( "nefLossless", SyntheticNef.Create(16, 16, 12, 34713, SyntheticNef.EncodeLossless12(Samples(16 * 16), 16, 16, new ushort[] { 2048, 2048, 2048, 2048 }), "NIKON CORPORATION", "NIKON D850", [SyntheticNef.LosslessLinearization(new ushort[] { 2048, 2048, 2048, 2048 })]) ),
		( "raf12", SyntheticRaf.Create(16, 16, 12, SyntheticRaf.Packed12(Samples(16 * 16)), "X-A2") )
	];

	[TestMethod]
	public void CorruptFiles_AreRejectedCleanly()
	{
		var rnd = new Random(2024);
		var failures = new List<string>();
		var watch = System.Diagnostics.Stopwatch.StartNew();
		foreach ( var (name, original) in Originals() )
		{
			Assert.IsNotNull(RawRenderer.Render(RawDecoder.Decode(original)));
			for ( var n = 0; n < 800; n++ )
			{
				try
				{
					RawRenderer.Render(RawDecoder.Decode(Mutate(original, rnd)));
				}
				catch ( Exception e ) when ( e is InvalidDataException or NotSupportedException )
				{
					// expected
				}
				catch ( Exception e )
				{
					failures.Add($"{name} mutation {n}: {e.GetType().Name} {e.Message}\n" +
					                 string.Join("\n", ( e.StackTrace ?? "" ).Split('\n').Take(3)));
				}
			}
		}

		Assert.IsEmpty(failures, string.Join("\n", failures));
		// Shared CI runners are several times slower than a dev machine, so this is a
		// generous guard against pathological blow-ups, not a performance benchmark.
		Assert.IsLessThan(180_000, watch.ElapsedMilliseconds);
	}

	[TestMethod]
	[DataRow(60000u, 60000u)] // over the pixel limit
	[DataRow(11000u, 11000u)] // within the limit, but a 2 KB file cannot hold it
	public void HugeDimensions_InTinyFile_AreRejectedWithoutAllocating(uint width, uint height)
	{
		var file = SyntheticDng.Uncompressed16(Samples(16 * 16), 16, 16);
		SyntheticTiff.PatchValue(file, 256, width);
		SyntheticTiff.PatchValue(file, 257, height);
		var before = GC.GetTotalAllocatedBytes(true);

		Assert.ThrowsExactly<InvalidDataException>(() => RawDecoder.Decode(file));

		Assert.IsLessThan(50_000_000, GC.GetTotalAllocatedBytes(true) - before);
	}

	[TestMethod]
	public void CancelledDeadline_StopsTheDecode()
	{
		var file = SyntheticDng.Uncompressed16(Samples(16 * 16), 16, 16);
		using var cts = new CancellationTokenSource();
		cts.Cancel();
		using var deadline = RawDeadline.Begin(cts.Token);

		Assert.ThrowsExactly<OperationCanceledException>(() => RawDecoder.Decode(file));
	}
}
