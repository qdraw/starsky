using System;

namespace starsky.foundation.database.Helpers;

public static class InstanceId
{
	/// <summary>
	///     Generate a fresh xmpMM:InstanceID value.
	/// </summary>
	public static string CreateNewInstanceId()
	{
		return $"xmp.iid:{Guid.NewGuid():D}";
	}
}
