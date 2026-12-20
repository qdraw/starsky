namespace starsky.feature.mailimport.Interfaces;

public interface IMailImportService
{
	bool IsSyncInProgress { get; }

	Dictionary<string, MailImportResult> LastSyncResults { get; }

	Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default);

	Task<MailImportResult> SyncAsync(string accountId, MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default);
}
