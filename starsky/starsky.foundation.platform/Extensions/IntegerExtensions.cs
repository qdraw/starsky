using System;

namespace starsky.foundation.platform.Extensions;

public static class IntegerExtensions
{
	/// <summary>
	/// Creates a Guid representation of the provided integer value by invoking
	/// an internal conversion method.
	/// </summary>
	/// <param name="i">The integer value to convert into a Guid.</param>
	/// <returns>A Guid representation of the provided integer value.</returns>
	public static Guid CreateGuid(this int i)
	{
		return IntegerToGuid(i);
	}

	/// <summary>
	/// Converts an integer value (including negative values) to a Guid.
	/// </summary>
	/// <param name="value">The integer value to convert to a Guid.</param>
	/// <returns>A Guid representation of the provided integer value.</returns>
	private static Guid IntegerToGuid(int value)
	{
		// bytes-based so negative values do not break parsing (no '-' in a string)
		return new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
	}
}
