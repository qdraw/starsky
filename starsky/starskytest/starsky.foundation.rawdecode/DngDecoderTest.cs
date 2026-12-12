using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Decoders;
using Entry = starskytest.starsky.foundation.rawdecode.SyntheticNef.Entry;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>DNG decoder: colour matrix selection and levels that are not finite</summary>
[TestClass]
public sealed class DngDecoderTest
{
	private static byte[] Dng(List<Entry> extra)
	{
		var entries = DngBlocksTest.Common(16, 16, 16, 1);
		entries.AddRange(extra);
		return DngBlocksTest.Build(entries, false, false, DngBlocksTest.Le16(DngBlocksTest.Pattern()));
	}

	private static readonly uint[] Identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];

	private static Entry Floats(ushort tag, params float[] values)
	{
		var bytes = values.SelectMany(BitConverter.GetBytes).ToArray();
		return new Entry(tag, 11, ( uint ) values.Length, bytes);
	}


	/// <summary>
	///     <c>values.All(double.IsFinite)</c> caches its delegate in one static field that every call
	///     site of the class checks, so in one process only the first site to run sees it empty.
	///     Emptying it lets the site under test take that branch too.
	/// </summary>
	private static void ForgetFiniteCheckDelegate()
	{
		foreach ( var cache in typeof(DngDecoder).GetNestedTypes(BindingFlags.NonPublic)
					 .Where(t => t.Name == "<>O") )
		{
			foreach ( var field in cache.GetFields(BindingFlags.Static | BindingFlags.Public |
												   BindingFlags.NonPublic) )
			{
				field.SetValue(null, null);
			}
		}
	}

	[TestMethod]
	public void Dng_D65AsSecondIlluminantWithDaylightFirst_UsesTheSecondMatrix()
	{
		var raw = DngDecoder.Decode(Dng(
		[
			SyntheticNef.Short(50778, 1), SyntheticNef.Short(50779, 21),
			SyntheticTiff.Rational(50721, Identity),
			SyntheticTiff.Rational(50722, 2, 0, 0, 0, 2, 0, 0, 0, 2)
		]));
		Assert.AreEqual(2, raw.ColorMatrix![0]);
	}

	[TestMethod]
	public void Dng_OtherDaylightAsSecondIlluminantWithDaylightFirst_UsesTheFirstMatrix()
	{
		var raw = DngDecoder.Decode(Dng(
		[
			SyntheticNef.Short(50778, 1), SyntheticNef.Short(50779, 20),
			SyntheticTiff.Rational(50721, Identity),
			SyntheticTiff.Rational(50722, 2, 0, 0, 0, 2, 0, 0, 0, 2)
		]));
		Assert.AreEqual(1, raw.ColorMatrix![0]);
	}

	[TestMethod]
	public void Dng_AnalogBalanceThatIsNotFinite_IsIgnored()
	{
		ForgetFiniteCheckDelegate();
		var raw = DngDecoder.Decode(Dng(
			[SyntheticTiff.Rational(50721, Identity), Floats(50727, float.NaN, 1, 1)]));
		Assert.AreEqual(1, raw.ColorMatrix![0]);
	}

	[TestMethod]
	public void Dng_AnalogBalanceThatIsNotThreeLong_IsIgnored()
	{
		var raw = DngDecoder.Decode(Dng(
			[SyntheticTiff.Rational(50721, Identity), SyntheticTiff.Rational(50727, 2, 3)]));
		Assert.AreEqual(1, raw.ColorMatrix![0]);
	}

	[TestMethod]
	public void Dng_CameraCalibrationThatIsNotFinite_IsIgnored()
	{
		ForgetFiniteCheckDelegate();
		var raw = DngDecoder.Decode(Dng(
		[
			SyntheticTiff.Rational(50721, Identity),
			Floats(50723, float.NaN, 0, 0, 0, 1, 0, 0, 0, 1)
		]));
		Assert.AreEqual(1, raw.ColorMatrix![0]);
	}

	[TestMethod]
	public void Dng_BlackLevelDeltaThatIsNotFinite_AddsNothing()
	{
		ForgetFiniteCheckDelegate();
		var raw = DngDecoder.Decode(Dng(
			[SyntheticNef.Short(50714, 64), Floats(50715, float.NaN)]));
		Assert.AreSequenceEqual(new double[] { 64, 64, 64, 64 }, raw.BlackLevel);
	}
}
