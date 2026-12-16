using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Helpers;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class PluginCapabilityPolicyTest
{
	private static readonly string[] Known = ["http.get", "log"];

	[TestMethod]
	public void Known_IsEmpty_UntilAHostFunctionExists()
	{
		Assert.IsEmpty(PluginCapabilityPolicy.Known);
	}

	[TestMethod]
	public void Check_NothingRequested_IsAllowed()
	{
		Assert.IsEmpty(PluginCapabilityPolicy.Check([], null, Known));
		Assert.IsEmpty(PluginCapabilityPolicy.Check(null, null, Known));
	}

	[TestMethod]
	public void Check_KnownAndGranted_IsAllowed()
	{
		var errors = PluginCapabilityPolicy.Check(["log"], ["log", "http.get"], Known);

		Assert.IsEmpty(errors);
	}

	[TestMethod]
	public void Check_KnownButNotGranted_IsDenied()
	{
		var errors = PluginCapabilityPolicy.Check(["http.get"], ["log"], Known);

		Assert.HasCount(1, errors);
		Assert.Contains("not granted", errors[0]);
	}

	[TestMethod]
	public void Check_NullGrants_DeniesEverything()
	{
		var errors = PluginCapabilityPolicy.Check(["log"], null, Known);

		Assert.HasCount(1, errors);
	}

	[TestMethod]
	public void Check_UnknownEvenWhenGranted_IsDenied()
	{
		var errors = PluginCapabilityPolicy.Check(["fs.write"], ["fs.write"],
			new List<string>(Known));

		Assert.HasCount(1, errors);
		Assert.Contains("unknown capability", errors[0]);
	}
}
