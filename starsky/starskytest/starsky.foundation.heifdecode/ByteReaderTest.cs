using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Container;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class ByteReaderTest
{
	[TestMethod]
	[DataRow(-1, 2)]
	[DataRow(3, 2)]
	[DataRow(0, 5)]
	public void ByteReader_RangeOutsideTheData_Throws(int start, int end)
	{
		Assert.ThrowsExactly<InvalidDataException>(() => new ByteReader(new byte[4], start, end));
	}

	[TestMethod]
	public void ByteReader_CString_TerminatedAndUnterminated()
	{
		var reader = new ByteReader([( byte ) 'a', ( byte ) 'b', 0, ( byte ) 'c', ( byte ) 'd']);

		Assert.AreEqual("ab", reader.CString());
		Assert.AreEqual(3, reader.Position);
		Assert.AreEqual("cd", reader.CString());
		Assert.AreEqual(5, reader.Position);
	}
}
