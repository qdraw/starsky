using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MimeKit;
using starsky.feature.mailimport.Helpers;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.injection;
using starsky.foundation.platform.Models;

namespace starsky.feature.mailimport.Clients;

[Service(typeof(IMailImportClient), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class MailKitMailImportClient : IMailImportClient
{
	public async Task<IMailImportSession> OpenAsync(MailImportAccountSettings account,
		CancellationToken cancellationToken)
	{
		var (host, port) = MailProviderPresets.Resolve(account);
		if ( host == null )
		{
			throw new InvalidOperationException(
				$"No host for provider '{account.Provider}', set 'Host'");
		}

		// CRL/OCSP endpoints are often unreachable (firewall, proxy, container) and MailKit then
		// fails the handshake with "incomplete certificate revocation check". The chain and
		// host name are still validated.
		var client = new ImapClient { CheckCertificateRevocation = false };
		try
		{
			await client.ConnectAsync(host, port,
				account.UseSsl
					? SecureSocketOptions.SslOnConnect
					: SecureSocketOptions.StartTlsWhenAvailable, cancellationToken);
			await client.AuthenticateAsync(account.Username, account.Password,
				cancellationToken);

			var folder = string.Equals(account.Mailbox, "INBOX",
				StringComparison.OrdinalIgnoreCase)
				? client.Inbox
				: await client.GetFolderAsync(account.Mailbox, cancellationToken);
			await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
			return new MailKitSession(client, folder, account);
		}
		catch
		{
			await client.DisposeAsync();
			throw;
		}
	}

	/// <summary>
	///     Select the attachments of the mails that are new enough and have the label
	/// </summary>
	internal static List<MailAttachment> ToAttachments(IEnumerable<IMessageSummary> summaries,
		uint uidValidity, DateTime sinceUtc, string? label,
		Dictionary<string, (UniqueId uid, BodyPartBasic part)> parts)
	{
		var result = new List<MailAttachment>();
		foreach ( var summary in summaries.Where(s => IsWanted(s, sinceUtc, label)) )
		{
			// forwarded mails (message/rfc822) are no media and cannot be decoded as a file
			foreach ( var part in summary.Attachments.Where(p => p is not BodyPartMessage) )
			{
				var key = $"{uidValidity}:{summary.UniqueId.Id}:{part.PartSpecifier}";
				parts[key] = ( summary.UniqueId, part );
				result.Add(new MailAttachment
				{
					Key = key,
					FileName = part.FileName ?? string.Empty,
					Uid = summary.UniqueId.Id,
					PartSpecifier = part.PartSpecifier
				});
			}
		}

		return result;
	}

	private static bool IsWanted(IMessageSummary summary, DateTime sinceUtc, string? label)
	{
		// SINCE is date based, so filter on the exact moment
		if ( summary.InternalDate.HasValue &&
			 summary.InternalDate.Value.UtcDateTime < sinceUtc )
		{
			return false;
		}

		return string.IsNullOrWhiteSpace(label) ||
			   ( summary.GMailLabels?.Contains(label, StringComparer.OrdinalIgnoreCase) ?? false );
	}

	internal static MessageSummaryItems FetchItems(string? label, ImapCapabilities capabilities)
	{
		var items = MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure |
					MessageSummaryItems.InternalDate;
		if ( string.IsNullOrWhiteSpace(label) )
		{
			return items;
		}

		// ignoring the filter would import every mail
		if ( !capabilities.Contains(ImapCapability.GMailExt1) )
		{
			throw new NotSupportedException("RequiredLabel is only supported by Gmail servers");
		}

		return items | MessageSummaryItems.GMailLabels;
	}

	private sealed class MailKitSession(
		ImapClient client,
		IMailFolder folder,
		MailImportAccountSettings account) : IMailImportSession
	{
		private readonly Dictionary<string, (UniqueId uid, BodyPartBasic part)> _parts = new();

		public async Task<List<MailAttachment>> ListAttachmentsAsync(DateTime sinceUtc,
			CancellationToken cancellationToken)
		{
			var label = account.RequiredLabel;
			var items = FetchItems(label, client.Capabilities);

			var uids = await folder.SearchAsync(
				SearchQuery.DeliveredAfter(sinceUtc.Date), cancellationToken);
			var summaries = await folder.FetchAsync(uids, items, cancellationToken);
			return ToAttachments(summaries, folder.UidValidity, sinceUtc, label, _parts);
		}

		public async Task<string> DownloadAsync(MailAttachment attachment, string localFolder,
			string localFileName, CancellationToken cancellationToken)
		{
			if ( !_parts.TryGetValue(attachment.Key, out var item) )
			{
				throw new KeyNotFoundException($"Attachment {attachment.Key} not listed");
			}

			var entity = await folder.GetBodyPartAsync(item.uid, item.part, cancellationToken);
			if ( entity is not MimePart mimePart || mimePart.Content == null )
			{
				throw new InvalidDataException("Attachment has no content");
			}

			Directory.CreateDirectory(localFolder);
			var path = Path.Combine(localFolder, localFileName);
			await using var stream = File.Create(path);
			await mimePart.Content.DecodeToAsync(stream, cancellationToken);
			return path;
		}

		public async ValueTask DisposeAsync()
		{
			try
			{
				if ( client.IsConnected )
				{
					await client.DisconnectAsync(true);
				}
			}
			finally
			{
				await client.DisposeAsync();
			}
		}
	}
}
