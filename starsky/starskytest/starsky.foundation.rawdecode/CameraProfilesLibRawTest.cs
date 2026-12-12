using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>The generated per model matrices from LibRaw and how they are looked up</summary>
[TestClass]
public sealed class CameraProfilesLibRawTest
{
	[TestMethod]
	public void Table_RowsSumToOneAndAreFinite()
	{
		Assert.IsGreaterThan(700, LibRawCameraProfiles.Table.Length);
		foreach ( var (brand, prefix, m) in LibRawCameraProfiles.Table )
		{
			Assert.HasCount(9, m, $"{brand} {prefix}");
			Assert.IsTrue(m.All(double.IsFinite), $"{brand} {prefix}");
			for ( var r = 0; r < 3; r++ )
			{
				Assert.AreEqual(1.0, m[r * 3] + m[( r * 3 ) + 1] + m[( r * 3 ) + 2], 0.002,
					$"{brand} {prefix} row {r}");
			}
		}
	}

	[TestMethod]
	public void Find_ModelWithoutSample_UsesTheLibRawMatrixNotTheBrandOne()
	{
		var d850 = CameraProfiles.Find("NIKON CORPORATION", "NIKON D850");
		Assert.IsNotNull(d850);
		Assert.AreNotEqual(CameraProfiles.Find("NIKON", "COOLPIX UNKNOWN")![0], d850[0]);
		Assert.AreEqual(1.4010, d850[0], 1e-4);
	}

	[TestMethod]
	public void Find_ModelNameWithOrWithoutBrand_IsMatched()
	{
		var withBrand = CameraProfiles.Find("Canon", "Canon EOS 5D Mark III");
		var without = CameraProfiles.Find("Canon", "EOS 5D Mark III");
		Assert.IsNotNull(withBrand);
		Assert.AreSequenceEqual(withBrand, without!);
	}

	[TestMethod]
	public void Find_FittedProfile_WinsOverLibRaw()
	{
		var fitted = CameraProfiles.Find("Canon", "Canon EOS 5D Mark II")!;
		var libRaw = LibRawCameraProfiles.Table.First(r => r.Brand == "canon" && r.Prefix == "eos5dmarkii");
		Assert.AreNotEqual(libRaw.Matrix[0], fitted[0]);
	}

	[TestMethod]
	public void Find_UnknownBrandAndModel_IsNull()
	{
		Assert.IsNull(CameraProfiles.Find("Nobody", "Nothing 1"));
	}

	[TestMethod]
	public void CameraProfiles_Find_PrefersTheModelOverTheBrand()
	{
		var exact = CameraProfiles.Find("Canon", "Canon EOS 5D Mark II");
		Assert.IsNotNull(exact);
		Assert.AreNotSame(CameraProfiles.Find("Canon", "Canon EOS 99"), exact);
		Assert.IsNotNull(CameraProfiles.Find("Canon", "Canon EOS 99"));
		Assert.IsNull(CameraProfiles.Find("No such make", "No such model"));
	}
}
