using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Extensions;

namespace starskytest.starsky.foundation.platform.Extensions;

[TestClass]
public sealed class IntegerExtensionsTest
{
	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	[DataRow(10)]
	[DataRow(int.MaxValue)]
	[DataRow(-1)]
	[DataRow(-5)]
	[DataRow(int.MinValue)]
	public void CreateGuid_DoesNotThrow_AndIsNotEmptyExceptZero(int value)
	{
		var guid = value.CreateGuid();
		Assert.AreEqual(value == 0, guid == Guid.Empty);
	}

	[TestMethod]
	public void CreateGuid_SameInput_SameGuid()
	{
		Assert.AreEqual(( 42 ).CreateGuid(), ( 42 ).CreateGuid());
	}

	[TestMethod]
	public void CreateGuid_DifferentInput_DifferentGuid()
	{
		Assert.AreNotEqual(( 1 ).CreateGuid(), ( -1 ).CreateGuid());
		Assert.AreNotEqual(( 1 ).CreateGuid(), ( 2 ).CreateGuid());
	}
}
