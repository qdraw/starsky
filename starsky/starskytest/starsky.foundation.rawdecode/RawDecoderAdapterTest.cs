using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using global::starsky.foundation.rawdecode;

namespace starskytest.starsky.foundation.rawdecode;

/// <summary>RawDecoderAdapter: name and detection delegate</summary>
[TestClass]
public sealed class RawDecoderAdapterTest
{
	[TestMethod]
	public void Adapter_ExposesItsName()
	{
		var adapter = new RawDecoderAdapter("x", _ => false, _ => throw new NotSupportedException());
		Assert.AreEqual("x", adapter.Name);
		Assert.IsFalse(adapter.CanDecode([]));
	}
}
