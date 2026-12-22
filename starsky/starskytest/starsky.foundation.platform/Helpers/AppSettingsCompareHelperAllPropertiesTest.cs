using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;

namespace starskytest.starsky.foundation.platform.Helpers;

/// <summary>
///     Guards that a setting from a patch file is never silently dropped by the merge
/// </summary>
[TestClass]
public sealed class AppSettingsCompareHelperAllPropertiesTest
{
	/// <summary>
	///     For properties whose setter rejects the generic sample value of <see cref="CreateValue" />
	/// </summary>
	private static readonly Dictionary<string, object> SampleValues = new()
	{
		{ nameof(AppSettings.DatabaseConnection), "Data Source=/test_value" },
		{ nameof(AppSettings.CameraTimeZone), "America/New_York" },
		{ nameof(AppSettings.Structure), new AppSettingsStructureModel("/yyyy/{filenamebase}.ext") },
		{
			// the setter only accepts existing role names
			nameof(AppSettings.AccountRolesByEmailRegisterOverwrite),
			new Dictionary<string, string> { { "test@example.com", "User" } }
		}
	};

	/// <summary>
	///     Fails when a property is added to AppSettings that AppSettingsCompareHelper skips
	/// </summary>
	[TestMethod]
	public void Compare_CopiesEverySettableProperty()
	{
		var skipped = new List<string>();
		var withoutSample = new List<string>();

		foreach ( var property in typeof(AppSettings).GetProperties()
					 .Where(p => p.SetMethod?.IsPublic == true &&
								 // derived values that are never read from a file
								 p.GetCustomAttribute<JsonIgnoreAttribute>() == null) )
		{
			var update = new AppSettings();
			if ( !TrySetSampleValue(property, update) )
			{
				withoutSample.Add(property.Name);
				continue;
			}

			var source = new AppSettings();
			AppSettingsCompareHelper.Compare(source, update);

			if ( Serialize(property, source) != Serialize(property, update) )
			{
				skipped.Add(property.Name);
			}
		}

		Assert.IsEmpty(withoutSample,
			$"Add a value to {nameof(SampleValues)} in this test for: " +
			string.Join(", ", withoutSample));
		Assert.IsEmpty(skipped,
			$"{nameof(AppSettingsCompareHelper)} drops these settings from a patch file, " +
			$"add them to {nameof(AppSettingsCompareHelper.Compare)}: " +
			string.Join(", ", skipped));
	}

	/// <returns>false when the property still has its default value afterwards</returns>
	private static bool TrySetSampleValue(PropertyInfo property, AppSettings appSettings)
	{
		try
		{
			var value = SampleValues.TryGetValue(property.Name, out var sample)
				? sample
				: CreateValue(property.PropertyType, property.GetValue(appSettings));
			property.SetValue(appSettings, value);
		}
		catch ( Exception )
		{
			// unknown type or a validating setter, reported by the caller with the name
			return false;
		}

		return Serialize(property, appSettings) != Serialize(property, new AppSettings());
	}

	private static string Serialize(PropertyInfo property, AppSettings appSettings)
	{
		return JsonSerializer.Serialize(property.GetValue(appSettings), property.PropertyType);
	}

	private static object CreateValue(Type type, object? current)
	{
		type = Nullable.GetUnderlyingType(type) ?? type;

		if ( type == typeof(bool) )
		{
			return current is not true;
		}

		if ( type == typeof(int) )
		{
			return 1234;
		}

		if ( type == typeof(double) )
		{
			return 1234.5;
		}

		if ( type == typeof(string) )
		{
			return "/test_value";
		}

		if ( type.IsEnum )
		{
			return Enum.GetValues(type).Cast<object>().Last(value => !value.Equals(current));
		}

		var instance = Activator.CreateInstance(type)!;
		switch ( instance )
		{
			case IDictionary dictionary:
				var valueType = type.GetGenericArguments()[1];
				dictionary.Add("test_key", CreateValue(valueType, null));
				break;
			case IList list:
				list.Add(CreateValue(type.GetGenericArguments()[0], null));
				break;
			default:
				// change the first property that accepts a simple value
				var child = type.GetProperties().First(p => p.SetMethod?.IsPublic == true);
				child.SetValue(instance,
					CreateValue(child.PropertyType, child.GetValue(instance)));
				break;
		}

		return instance;
	}
}
