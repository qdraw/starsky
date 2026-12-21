namespace starsky.feature.mailimport;

/// <summary>
///     Reference to an attachment in a mailbox, the content is not downloaded yet
/// </summary>
public class MailAttachment
{
	/// <summary>
	///     Unique within the mailbox (UidValidity + Uid), used to skip already processed items
	/// </summary>
	public string Key { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;
	public uint Uid { get; set; }
	public string PartSpecifier { get; set; } = string.Empty;
}
