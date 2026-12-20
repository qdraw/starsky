namespace starsky.feature.mailimport;

public class MailImportResult
{
	public string AccountId { get; set; } = string.Empty;
	public DateTime StartTime { get; set; }
	public DateTime EndTime { get; set; }
	public MailImportTriggerType TriggerType { get; set; }
	public int AttachmentsFound { get; set; }
	public int AttachmentsImportedSuccessfully { get; set; }
	public int AttachmentsSkipped { get; set; }
	public int AttachmentsFailed { get; set; }
	public List<string> Errors { get; set; } = [];
	public List<string> SuccessfulFiles { get; set; } = [];
	public List<string> FailedFiles { get; set; } = [];
	public bool Success => AttachmentsFailed == 0 && Errors.Count == 0;
	public bool SkippedNoInput { get; set; }
}

public enum MailImportTriggerType
{
	Scheduled,
	Manual
}
