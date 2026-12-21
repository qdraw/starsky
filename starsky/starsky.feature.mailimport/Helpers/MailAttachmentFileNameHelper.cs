using System.Text.RegularExpressions;

namespace starsky.feature.mailimport.Helpers;

public static partial class MailAttachmentFileNameHelper
{
	/// <summary>
	///     Make a safe file name: lower case, no spaces, no path characters, keeps dots
	/// </summary>
	public static string Slugify(string? fileName)
	{
		var name = Path.GetFileName(( fileName ?? string.Empty ).Trim().Replace('\\', '/'));
		name = name.ToLowerInvariant();
		name = WhiteSpace().Replace(name, "-");
		name = NonWord().Replace(name, string.Empty);
		name = MultipleDashes().Replace(name, "-");
		name = name.Trim('-');
		return string.IsNullOrEmpty(name) ? "attachment" : name;
	}

	[GeneratedRegex(@"\s+")]
	private static partial Regex WhiteSpace();

	[GeneratedRegex(@"[^\w\-\.]+")]
	private static partial Regex NonWord();

	[GeneratedRegex(@"\-\-+")]
	private static partial Regex MultipleDashes();
}
