using System;
using starsky.foundation.platform.Models;

namespace starsky.foundation.plugins.Models;

/// <summary>
///     Effective (clamped) sandbox limits
/// </summary>
public sealed record PluginLimits(
	int MaxExecutionMilliseconds,
	ulong MaxFuel,
	long MaxMemoryBytes,
	int MaxInputBytes,
	int MaxOutputBytes,
	int MaxWasmFileBytes,
	int MaxTagsPerResult,
	int MaxTagLength,
	int MaxStoredResults,
	TimeSpan ResultTimeToLive)
{
	/// <summary>
	///     Take the settings, replace invalid values (zero/negative) by the defaults
	///     and clamp to the hard upper bounds
	/// </summary>
	public static PluginLimits From(AppSettingsPluginsModel? settings)
	{
		var d = new AppSettingsPluginsModel();
		var s = settings ?? d;
		return new PluginLimits(
			Clamp(s.MaxExecutionMilliseconds, d.MaxExecutionMilliseconds,
				AppSettingsPluginsModel.MaxAllowedExecutionMilliseconds),
			s.MaxFuel == 0 ? d.MaxFuel : s.MaxFuel,
			Clamp(s.MaxMemoryBytes, d.MaxMemoryBytes,
				AppSettingsPluginsModel.MaxAllowedMemoryBytes),
			Clamp(s.MaxInputBytes, d.MaxInputBytes,
				AppSettingsPluginsModel.MaxAllowedInputOutputBytes),
			Clamp(s.MaxOutputBytes, d.MaxOutputBytes,
				AppSettingsPluginsModel.MaxAllowedInputOutputBytes),
			Clamp(s.MaxWasmFileBytes, d.MaxWasmFileBytes, 50 * 1024 * 1024),
			Clamp(s.MaxTagsPerResult, d.MaxTagsPerResult, 200),
			Clamp(s.MaxTagLength, d.MaxTagLength, 256),
			Clamp(s.MaxStoredResults, d.MaxStoredResults,
				AppSettingsPluginsModel.MaxAllowedStoredResults),
			TimeSpan.FromMinutes(Clamp(s.ResultTimeToLiveMinutes, d.ResultTimeToLiveMinutes,
				7 * 24 * 60)));
	}

	private static T Clamp<T>(T value, T fallback, T max) where T : IComparable<T>
	{
		if ( value.CompareTo(default!) <= 0 )
		{
			return fallback;
		}

		return value.CompareTo(max) > 0 ? max : value;
	}
}
