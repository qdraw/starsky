using starsky.foundation.platform.Models;

namespace starsky.feature.mailimport.Helpers;

public static class MailProviderPresets
{
	private static readonly Dictionary<string, string> Hosts =
		new(StringComparer.OrdinalIgnoreCase)
		{
			{ "gmail", "imap.gmail.com" },
			{ "outlook", "outlook.office365.com" },
			{ "icloud", "imap.mail.me.com" },
			{ "yahoo", "imap.mail.yahoo.com" }
		};

	/// <summary>
	///     Host and port of the account; explicit Host/Port overwrite the preset
	/// </summary>
	/// <returns>null host when the provider is unknown and no host is set</returns>
	public static (string? host, int port) Resolve(MailImportAccountSettings account)
	{
		var host = account.Host;
		if ( string.IsNullOrWhiteSpace(host) )
		{
			host = Hosts.GetValueOrDefault(account.Provider);
		}

		var port = account.Port > 0 ? account.Port : 993;
		return ( string.IsNullOrWhiteSpace(host) ? null : host, port );
	}

	public static bool IsGmail(MailImportAccountSettings account)
	{
		return account.Provider.Equals("gmail", StringComparison.OrdinalIgnoreCase);
	}
}
