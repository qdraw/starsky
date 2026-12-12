using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

/// <summary>Edge cases of slice_segment_data() parsing</summary>
[TestClass]
public sealed class SliceDataParserTest
{
	private static IEnumerable<byte[]> Streams()
	{
		yield return HevcTestStreams.A8BitWpp;
		yield return HevcTestStreams.B10BitCrop;
		yield return HevcTestStreams.CGray;
		yield return HevcTestStreams.DScalingList;
		yield return HevcTestStreams.EVui;
		yield return HevcTestStreams.FTools;
		foreach ( var s in HevcChroma422Streams.All )
		{
			yield return s.Stream();
		}

		foreach ( var s in HevcReconstructionStreams.All )
		{
			yield return s.Stream();
		}

		foreach ( var s in HevcLoopFilterStreams.All )
		{
			yield return s.Stream();
		}
	}

	private static HevcPicture PictureOf(byte[] annexB)
	{
		var nals = SyntheticHevc.SplitAnnexB(annexB);
		var config = new HevcConfig(1, 0, 1, 8, 8, 4, []);
		return HevcPicture.Parse(config, SyntheticHevc.LengthPrefixed(nals));
	}

	private static void Set(object target, string name, object value)
	{
		target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!
			.SetValue(target, value);
	}

	/// <summary>Garbage in, but only the documented exceptions out</summary>
	private static void RunTolerant(PictureSyntaxState state, SliceSegment segment, int perturb = 0,
		Action? onCtu = null)
	{
		try
		{
			// the sink runs after each CTU, so the state can be bent behind the parser's back
			new SliceDataParser(state, segment, ctu =>
			{
				onCtu?.Invoke();
				if ( ( perturb & 1 ) != 0 )
				{
					state.SliceAddrRsOfCtb[ctu.CtbAddrRs] = 99;
				}

				if ( ( perturb & 4 ) != 0 && ctu.CtbAddrRs == state.Sps.PicWidthInCtbs - 1 )
				{
					// the CTB above and to the right of the next row start now belongs to another slice
					state.SliceAddrRsOfCtb[1] = 99;
				}

				if ( ( perturb & 2 ) != 0 )
				{
					state.SaoOfCtb[ctu.CtbAddrRs] = null;
				}
			}).Parse();
		}
		catch ( InvalidDataException )
		{
			// corrupt data is expected
		}
		catch ( NotSupportedException )
		{
			// PCM and unsupported range extension tools
		}
	}

	private static void Mutate(HevcPicture picture, Random rnd, out SliceSegment segment,
		out PictureSyntaxState state)
	{
		var sps = picture.Sps;
		var pps = picture.Pps;
		var flags = rnd.Next();
		bool Flag(int bit) => ( ( flags >> bit ) & 1 ) == 1;

		if ( Flag(0) )
		{
			Set(pps, nameof(Pps.CuQpDeltaEnabled), true);
			Set(pps, nameof(Pps.DiffCuQpDeltaDepth), rnd.Next(0, 2));
		}

		Set(pps, nameof(Pps.SignDataHidingEnabled), Flag(1));
		Set(pps, nameof(Pps.TransquantBypassEnabled), Flag(2));
		Set(pps, nameof(Pps.TransformSkipEnabled), Flag(3));
		Set(pps, nameof(Pps.DependentSliceSegmentsEnabled), Flag(4));
		if ( Flag(5) )
		{
			Set(pps, nameof(Pps.ChromaQpOffsetListEnabled), true);
			Set(pps, nameof(Pps.DiffCuChromaQpOffsetDepth), rnd.Next(0, 2));
		}

		// the header flag below is only valid together with non-empty lists
		Set(pps, nameof(Pps.CbQpOffsetList), new[] { 1, -2, 3 });
		Set(pps, nameof(Pps.CrQpOffsetList), new[] { -1, 2, -3 });

		if ( Flag(6) && sps.PicWidthInCtbs >= 2 )
		{
			Set(pps, nameof(Pps.TilesEnabled), true);
			Set(pps, nameof(Pps.NumTileColumns), 2);
		}

		Set(pps, nameof(Pps.EntropyCodingSyncEnabled), Flag(7));
		Set(sps, nameof(Sps.ImplicitRdpcmEnabled), Flag(8));
		Set(sps, nameof(Sps.ExplicitRdpcmEnabled), Flag(9));
		Set(sps, nameof(Sps.TransformSkipContextEnabled), rnd.Next(16) == 0);
		Set(sps, nameof(Sps.PersistentRiceAdaptationEnabled), rnd.Next(16) == 0);
		if ( Flag(10) )
		{
			Set(sps, nameof(Sps.PcmEnabled), true);
			Set(sps, nameof(Sps.Log2MinPcmCbSize), 3);
			Set(sps, nameof(Sps.Log2MaxPcmCbSize), 5);
		}

		var original = picture.Slices[0];
		var data = ( byte[] ) original.Rbsp.Data.Clone();
		var start = original.Header.DataOffset;
		switch ( rnd.Next(5) )
		{
			case 1:
				rnd.NextBytes(data.AsSpan(start));
				break;
			case 2:
				Array.Fill(data, ( byte ) 0xFF, start, data.Length - start);
				break;
			case 3:
				Array.Fill(data, ( byte ) 0x00, start, data.Length - start);
				break;
			case 4:
				for ( var i = 0; i < 4; i++ )
				{
					data[rnd.Next(start, data.Length)] ^= ( byte ) ( 1 << rnd.Next(8) );
				}

				break;
		}

		var header = original.Header with
		{
			CuChromaQpOffsetEnabled = Flag(11),
			DependentSliceSegment = Flag(12),
			SaoLuma = Flag(13) ? !original.Header.SaoLuma : original.Header.SaoLuma,
			SaoChroma = Flag(14) ? !original.Header.SaoChroma : original.Header.SaoChroma
		};
		segment = new SliceSegment(header, new Rbsp(data, original.Rbsp.RemovedPositions));
		try
		{
			state = new PictureSyntaxState(sps, pps);
		}
		catch ( InvalidDataException )
		{
			state = new PictureSyntaxState(sps, Pps.Parse(SyntheticHevc.Pps(new SyntheticHevc.PpsOptions())));
		}

		if ( Flag(15) )
		{
			state.SegmentEndContexts = CabacContexts.Initialize(26);
		}

		if ( Flag(16) )
		{
			state.WppContexts = CabacContexts.Initialize(30);
		}

		if ( Flag(17) )
		{
			// a CTB that is already coded
			state.SliceAddrRsOfCtb[header.SegmentAddress] = 0;
		}
	}

	[TestMethod]
	public void MutatedStreams_OnlyDocumentedExceptions()
	{
		var rnd = new Random(12345);
		var runs = 0;
		foreach ( var stream in Streams() )
		{
			for ( var i = 0; i < 150; i++ )
			{
				var picture = PictureOf(stream);
				Mutate(picture, rnd, out var segment, out var state);
				RunTolerant(state, segment, rnd.Next(4));
				runs++;
			}
		}

		// reaching this point means every mutation threw only the documented exceptions
		Assert.AreEqual(Streams().Count() * 150, runs);
	}

	[TestMethod]
	public void TransformSkipContext_NotSupported()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		Set(picture.Sps, nameof(Sps.TransformSkipContextEnabled), true);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			PictureSyntaxParser.Parse(picture, _ => { }));
	}

	[TestMethod]
	public void PersistentRice_NotSupported()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		Set(picture.Sps, nameof(Sps.PersistentRiceAdaptationEnabled), true);
		Assert.ThrowsExactly<NotSupportedException>(() =>
			PictureSyntaxParser.Parse(picture, _ => { }));
	}

	[TestMethod]
	public void SameSliceTwice_CtbCodedTwice()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var twice = new HevcPicture
		{
			Sps = picture.Sps,
			Pps = picture.Pps,
			Slices = [picture.Slices[0], picture.Slices[0]]
		};
		Assert.ThrowsExactly<InvalidDataException>(() => PictureSyntaxParser.Parse(twice, _ => { }));
	}

	[TestMethod]
	public void DependentSlicesEnabled_StoresContexts()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		Set(picture.Pps, nameof(Pps.DependentSliceSegmentsEnabled), true);
		var ctus = 0;
		PictureSyntaxParser.Parse(picture, _ => ctus++);
		Assert.IsGreaterThan(0, ctus);
	}

	[TestMethod]
	public void SegmentWithoutEntryPoints_StillParses()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var segment = picture.Slices[0];
		var state = new PictureSyntaxState(picture.Sps, picture.Pps);
		new SliceDataParser(state, segment with { Header = segment.Header with { EntryPointOffsets = [] } },
			_ => { }).Parse();
		Assert.AreEqual(picture.Sps.PicSizeInCtbs, state.ParsedCtbs);
	}

	[TestMethod]
	public void TrailingData_ZeroWordsAllowed_NonZeroRejected()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var segment = picture.Slices[0];
		var padded = new SliceSegment(segment.Header,
			new Rbsp([.. segment.Rbsp.Data, 0, 0], segment.Rbsp.RemovedPositions));
		new SliceDataParser(new PictureSyntaxState(picture.Sps, picture.Pps), padded, _ => { }).Parse();

		var dirty = new SliceSegment(segment.Header,
			new Rbsp([.. segment.Rbsp.Data, 0, 1], segment.Rbsp.RemovedPositions));
		Assert.ThrowsExactly<InvalidDataException>(() =>
			new SliceDataParser(new PictureSyntaxState(picture.Sps, picture.Pps), dirty, _ => { }).Parse());
	}

	/// <summary>
	///     DecodeExpGolomb reads bypass bins only; with an all-ones stream the arithmetic decoder
	///     sits on a fixed point that yields ones forever, and a run of zeros then ends the prefix.
	/// </summary>
	[TestMethod]
	public void ExpGolomb_PrefixTooLongOrValueOutOfRange()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var original = picture.Slices[0];
		var decode = typeof(SliceDataParser).GetMethod("DecodeExpGolomb",
			BindingFlags.NonPublic | BindingFlags.Instance)!;
		var failures = 0;
		for ( var zeroStart = -1; zeroStart < 80; zeroStart++ )
		{
			var data = new byte[original.Header.DataOffset + 40];
			Array.Fill(data, ( byte ) 0xFF);
			for ( var bit = zeroStart; zeroStart >= 0 && bit < zeroStart + 9; bit++ )
			{
				data[original.Header.DataOffset + ( bit / 8 )] &= ( byte ) ~( 0x80 >> ( bit % 8 ) );
			}

			var segment = new SliceSegment(original.Header,
				new Rbsp(data, original.Rbsp.RemovedPositions));
			var parser = new SliceDataParser(new PictureSyntaxState(picture.Sps, picture.Pps), segment,
				_ => { });
			try
			{
				decode.Invoke(parser, [0]);
			}
			catch ( TargetInvocationException e ) when ( e.InnerException is InvalidDataException )
			{
				failures++;
			}
		}

		Assert.IsGreaterThan(0, failures);
	}

	[TestMethod]
	public void WavefrontRowStart_TopRightInOtherSlice()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var state = new PictureSyntaxState(picture.Sps, picture.Pps);
		RunTolerant(state, picture.Slices[0], 4);
		Assert.IsGreaterThan(picture.Sps.PicWidthInCtbs, state.ParsedCtbs);
	}

	/// <summary>
	///     A picture one CTB wide has no top-right neighbour at all. Random slice data is searched
	///     for a stream that survives the end of the first substream, so a second row is parsed.
	/// </summary>
	[TestMethod]
	public void WavefrontInSingleColumnPicture_NoTopRight()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		Set(picture.Sps, nameof(Sps.Width), picture.Sps.CtbSize);
		var original = picture.Slices[0];
		var found = false;
		for ( var seed = 0; seed < 20000 && !found; seed++ )
		{
			var data = ( byte[] ) original.Rbsp.Data.Clone();
			new Random(seed).NextBytes(data.AsSpan(original.Header.DataOffset));
			var segment = new SliceSegment(original.Header with { EntryPointOffsets = [] },
				new Rbsp(data, original.Rbsp.RemovedPositions));
			var ctus = 0;
			RunTolerant(new PictureSyntaxState(picture.Sps, picture.Pps), segment, 0, () => ctus++);
			found = ctus >= 2;
		}

		Assert.IsTrue(found);
	}

	private static SliceDataParser ParserOverBits(string bits)
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var original = picture.Slices[0];
		var data = new byte[original.Header.DataOffset + 40];
		Array.Fill(data, ( byte ) 0xFF);
		for ( var i = 0; i < bits.Length; i++ )
		{
			var index = original.Header.DataOffset + ( i / 8 );
			var mask = ( byte ) ( 0x80 >> ( i % 8 ) );
			data[index] = bits[i] == '1' ? ( byte ) ( data[index] | mask ) : ( byte ) ( data[index] & ~mask );
		}

		var segment = new SliceSegment(original.Header, new Rbsp(data, original.Rbsp.RemovedPositions));
		return new SliceDataParser(new PictureSyntaxState(picture.Sps, picture.Pps), segment, _ => { });
	}

	[TestMethod]
	public void ExpGolomb_ThirtyOneOnes_ValueOutOfRange()
	{
		// offset register starts at 509, the fixed point of an all-ones bypass stream; nine zero bits
		// later it drops below the range, which ends a prefix of exactly 31 ones
		var parser = ParserOverBits("111111101" + new string('1', 23) + new string('0', 9));
		var decode = typeof(SliceDataParser).GetMethod("DecodeExpGolomb",
			BindingFlags.NonPublic | BindingFlags.Instance)!;
		var e = Assert.ThrowsExactly<TargetInvocationException>(() => decode.Invoke(parser, [0]));
		Assert.IsInstanceOfType<InvalidDataException>(e.InnerException);
		Assert.Contains("out of range", e.InnerException!.Message);
	}

	[TestMethod]
	public void TopRightAvailable_FirstRow_IsFalse()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var parser = new SliceDataParser(new PictureSyntaxState(picture.Sps, picture.Pps),
			picture.Slices[0], _ => { });
		var method = typeof(SliceDataParser).GetMethod("TopRightAvailable",
			BindingFlags.NonPublic | BindingFlags.Instance)!;
		Assert.IsFalse(( bool ) method.Invoke(parser, [0])!);
	}

	[TestMethod]
	public void ChromaCbf_FourByFourRootWithoutParent_IsEmpty()
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var parser = new SliceDataParser(new PictureSyntaxState(picture.Sps, picture.Pps),
			picture.Slices[0], _ => { });
		var type = typeof(SliceDataParser);
		var node = Activator.CreateInstance(type.GetNestedType("TuNode", BindingFlags.NonPublic)!, 0, 0, 0, 0,
			2, 0, 0)!;
		var empty = Activator.CreateInstance(type.GetNestedType("ChromaCbf", BindingFlags.NonPublic)!, true,
			true, true, true)!;
		var method = type.GetMethod("ParseChromaCbf", BindingFlags.NonPublic | BindingFlags.Instance)!;
		var result = method.Invoke(parser, [node, empty, false])!;
		Assert.AreEqual(Activator.CreateInstance(result.GetType()), result);
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(true, false)]
	[DataRow(false, true)]
	public void SegmentStartingMidPicture_ContextsFromPreviousSegmentOrInitial(bool dependent,
		bool hasEndContexts)
	{
		var picture = PictureOf(HevcTestStreams.A8BitWpp);
		var original = picture.Slices[0];
		var segment = new SliceSegment(
			original.Header with { SegmentAddress = 1, DependentSliceSegment = dependent },
			original.Rbsp);
		var state = new PictureSyntaxState(picture.Sps, picture.Pps);
		if ( hasEndContexts )
		{
			state.SegmentEndContexts = CabacContexts.Initialize(30);
		}

		RunTolerant(state, segment);
		Assert.IsGreaterThan(0, state.ParsedCtbs);
	}
}

