using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode;
namespace starskytest.starsky.foundation.heifdecode;
[TestClass]
public sealed class TmpDump
{
	[TestMethod]
	public void Dump()
	{
		var img = HeifDecoder.Decode(File.ReadAllBytes("/Users/dion/data/testcontent/main/heic/Screenshot 2024-10-31 at 08.19.26 Lossless Alpha.heic"));
		File.WriteAllBytes("/tmp/ours_rgb.raw", img.Rgb);
		Assert.Fail($"DUMPED {img.Width}x{img.Height} alpha {img.Alpha != null}");
	}
}
