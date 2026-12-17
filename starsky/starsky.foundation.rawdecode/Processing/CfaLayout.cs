namespace starsky.foundation.rawdecode.Processing;

/// <summary>A CFA pattern repeats every 2 pixels (Bayer) or every 6 pixels (Fuji X-Trans)</summary>
internal static class CfaLayout
{
	public static int Period(byte[] pattern) => pattern.Length == 36 ? 6 : 2;

	public static int Cell(int period, int x, int y) => ( ( y % period ) * period ) + ( x % period );
}
