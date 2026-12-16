namespace starsky.foundation.plugins.Helpers;

/// <summary>
///     IWebLogger treats the message as a format string: braces in paths or plugin-provided
///     text would otherwise be read as placeholders
/// </summary>
internal static class LogText
{
	public static string Escape(string? value)
	{
		return ( value ?? string.Empty ).Replace("{", "{{").Replace("}", "}}");
	}
}
