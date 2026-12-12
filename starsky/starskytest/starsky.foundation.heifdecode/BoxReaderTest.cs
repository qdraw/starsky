using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class BoxReaderTest
{

	[TestMethod]
	public void BoxReader_UuidBox_SkipsTheExtendedType()
	{
		var data = SyntheticHeif.Concat(SyntheticHeif.U32(8 + 16 + 3), SyntheticHeif.Ascii("uuid"),
			new byte[16], [1, 2, 3]);
		var reader = new ByteReader(data);

		Assert.IsTrue(BoxReader.TryRead(reader, out var box));

		Assert.AreEqual("uuid", box.Type);
		Assert.AreEqual(24, box.ContentStart);
		Assert.AreEqual(27, box.End);
	}
}
