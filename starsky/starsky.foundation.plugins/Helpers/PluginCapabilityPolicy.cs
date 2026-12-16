using System;
using System.Collections.Generic;
using System.Linq;

namespace starsky.foundation.plugins.Helpers;

/// <summary>
///     Decides whether a plugin may be loaded given what it asks for and what the administrator
///     granted. Deny by default: unknown and ungranted capabilities both reject the plugin.
/// </summary>
public static class PluginCapabilityPolicy
{
	/// <summary>
	///     Capabilities this version of Starsky can provide. None yet: the sandbox has no host
	///     functions. A capability is only added here together with the host function that
	///     implements it and a security review of what it exposes.
	/// </summary>
	public static readonly IReadOnlyCollection<string> Known = [];

	public static List<string> Check(IReadOnlyList<string>? requested,
		IReadOnlyCollection<string>? granted, IReadOnlyCollection<string> known)
	{
		var errors = new List<string>();
		foreach ( var capability in requested ?? [] )
		{
			if ( !known.Contains(capability, StringComparer.Ordinal) )
			{
				errors.Add($"capability-denied: unknown capability '{capability}'");
			}
			else if ( granted == null || !granted.Contains(capability, StringComparer.Ordinal) )
			{
				errors.Add($"capability-denied: '{capability}' is not granted in the settings");
			}
		}

		return errors;
	}
}
