using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode.Tiff;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>ExifCfa: CFA pattern from the Exif IFD</summary>
[TestClass]
public sealed class ExifCfaTest
{
	[TestMethod]
	public void ExifCfa_WithoutExifIfd_IsNull()
	{
		var tiff = new SyntheticTiff();
		var bytes = tiff.Finish(tiff.WriteIfd([SyntheticNef.Long(256, 4)]));
		var reader = new TiffReader(bytes);
		Assert.IsNull(ExifCfa.Read(reader, reader.ReadIfdAt(reader.U32(4))));
	}
}
