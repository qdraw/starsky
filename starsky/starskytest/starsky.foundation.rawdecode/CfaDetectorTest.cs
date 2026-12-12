using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Processing;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>CfaDetector: pattern and white level detection</summary>
[TestClass]
public sealed class CfaDetectorTest
{
	private static ushort[] Tile(int a, int b, int c, int d, int size = 24)
	{
		var mosaic = new ushort[size * size];
		for ( var y = 0; y < size; y++ )
		{
			for ( var x = 0; x < size; x++ )
			{
				mosaic[( y * size ) + x] = ( ushort ) ( ( y & 1 ) == 0 ? ( x & 1 ) == 0 ? a : b : ( x & 1 ) == 0 ? c : d );
			}
		}

		return mosaic;
	}

	[TestMethod]
	public void CfaDetector_ChoosesTheOrderThatMakesTheWhiteBalanceNeutral()
	{
		double[] black = [0, 0, 0, 0];
		// green on cells 0 and 3, the other diagonal holds red/blue of different strength
		var mosaic = Tile(2000, 1000, 400, 2000);
		Assert.AreSequenceEqual(new byte[] { 1, 0, 2, 1 },
			CfaDetector.Detect(mosaic, 24, 24, black, [0.5, 1, 0.4])!);
		Assert.AreSequenceEqual(new byte[] { 1, 2, 0, 1 },
			CfaDetector.Detect(mosaic, 24, 24, black, [0.4, 1, 0.5])!);
	}

	[TestMethod]
	public void CfaDetector_WhenEvidenceIsWeak_ReturnsNull()
	{
		double[] black = [0, 0, 0, 0];
		var mosaic = Tile(2000, 700, 700, 2000);
		// red and blue look alike, so either order fits
		Assert.IsNull(CfaDetector.Detect(mosaic, 24, 24, black, [1, 1, 1]));
		// gains that cannot be inverted
		Assert.IsNull(CfaDetector.Detect(Tile(2000, 1000, 400, 2000), 24, 24, black, [-1, 1, 1]));
		// nothing above the black level
		Assert.IsNull(CfaDetector.Detect(Tile(2000, 1000, 400, 2000), 24, 24,
			[0, 1000, 400, 0], [0.5, 1, 0.4]));
	}

	[TestMethod]
	public void DetectWhiteLevel_OfAnEmptyMosaic_IsTheNominalLevel()
	{
		Assert.AreEqual(4095, CfaDetector.DetectWhiteLevel([], 4095, [0, 0, 0, 0]));
	}

	[TestMethod]
	public void CfaDetector_DetectWhiteLevel_KeepsTheNominalLevelWhenTheDataReachesIt()
	{
		Assert.AreEqual(1000, CfaDetector.DetectWhiteLevel([100, 1000], 1000, [0]));
		Assert.AreEqual(1000, CfaDetector.DetectWhiteLevel([], 1000, [0]));
		Assert.AreEqual(1000, CfaDetector.DetectWhiteLevel([100, 200], 1000, [0]));
	}
}
