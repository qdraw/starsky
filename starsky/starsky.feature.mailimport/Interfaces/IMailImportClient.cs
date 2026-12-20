using starsky.foundation.platform.Models;

namespace starsky.feature.mailimport.Interfaces;

/// <summary>
///     Opens connections to a mailbox
/// </summary>
public interface IMailImportClient
{
	Task<IMailImportSession> OpenAsync(MailImportAccountSettings account,
		CancellationToken cancellationToken);
}

/// <summary>
///     An open (authenticated) mailbox
/// </summary>
public interface IMailImportSession : IAsyncDisposable
{
	/// <summary>
	///     Attachments of mails received since the date (already filtered on label)
	/// </summary>
	Task<List<MailAttachment>> ListAttachmentsAsync(DateTime sinceUtc,
		CancellationToken cancellationToken);

	/// <summary>
	///     Download the attachment to the folder
	/// </summary>
	/// <returns>full path of the local file</returns>
	Task<string> DownloadAsync(MailAttachment attachment, string localFolder,
		string localFileName, CancellationToken cancellationToken);
}
