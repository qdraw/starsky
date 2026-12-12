using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class StRefPicSetTest
{
	private static BitReader ExplicitSet(int negative, int positive)
	{
		var w = new BitWriter();
		w.Ue(negative).Ue(positive);
		for ( var i = 0; i < negative + positive; i++ )
		{
			w.Ue(0).Flag(true);
		}

		return new BitReader(w.Trailing().ToArray());
	}

	private static StRefPicSet PredictFrom(int negative, int positive, int sign)
	{
		var reference = StRefPicSet.Parse(ExplicitSet(negative, positive), 0, [], 2);
		var w = new BitWriter();
		w.Flag(true).Bit(sign).Ue(0);
		for ( var j = 0; j <= negative + positive; j++ )
		{
			w.Flag(true);
		}

		return StRefPicSet.Parse(new BitReader(w.Trailing().ToArray()), 1, [reference], 2);
	}

	[TestMethod]
	public void StRefPicSet_PredictedFromMissingSet_IsRejected()
	{
		var w = new BitWriter();
		w.Flag(true).Bit(0).Ue(0).Flag(true).Flag(true);
		var reader = new BitReader(w.Trailing().ToArray());
		Assert.ThrowsExactly<InvalidDataException>(() => StRefPicSet.Parse(reader, 1, [], 2));
	}

	[TestMethod]
	public void StRefPicSet_PredictedSetWithTooManyNegativePictures_IsRejected()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => PredictFrom(16, 0, 1));
	}

	[TestMethod]
	public void StRefPicSet_PredictedSetWithTooManyPositivePictures_IsRejected()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => PredictFrom(0, 16, 0));
	}

	[TestMethod]
	public void StRefPicSet_PredictedSet_KeepsReferenceAndNewDelta()
	{
		var set = PredictFrom(2, 0, 1);
		Assert.AreEqual(3, set.NumNegativePics);
	}
}
