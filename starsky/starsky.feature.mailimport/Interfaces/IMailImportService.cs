namespace starsky.feature.mailimport.Interfaces;

public interface IMailImportService
{
	bool IsSyncInProgress { get; }

	bool IsSyncInProgressForTenant(string tenantId);

	Dictionary<string, MailImportResult> GetLastSyncResults();

	/// <summary>
	///     All enabled accounts that import into one tenant
	/// </summary>
	Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		string tenantId, CancellationToken cancellationToken = default);

	Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default);

	Task<MailImportResult> SyncAsync(string accountId, MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default);
}
