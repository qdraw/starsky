using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using starsky.feature.mailimport;
using starsky.feature.mailimport.Interfaces;

namespace starskytest.FakeMocks;

public class FakeIMailImportService : IMailImportService
{
	public List<(string id, MailImportTriggerType trigger)> Calls { get; } = [];
	public bool ThrowOnSync { get; set; }
	public bool IsSyncInProgress => false;
	public Dictionary<string, MailImportResult> LastSyncResults { get; } = new();

	public List<(string tenantId, MailImportTriggerType trigger)> TenantCalls { get; } = [];

	public bool IsSyncInProgressForTenant(string tenantId)
	{
		return false;
	}

	public Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		string tenantId, CancellationToken cancellationToken = default)
	{
		TenantCalls.Add((tenantId, triggerType));
		return Task.FromResult(new List<MailImportResult>());
	}

	public Dictionary<string, MailImportResult> GetLastSyncResults()
	{
		return new Dictionary<string, MailImportResult>(LastSyncResults);
	}

	public Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default)
	{
		return Task.FromResult(new List<MailImportResult>());
	}

	public Task<MailImportResult> SyncAsync(string accountId, MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default)
	{
		Calls.Add((accountId, triggerType));
		if ( ThrowOnSync )
		{
			throw new System.InvalidOperationException("boom");
		}

		return Task.FromResult(new MailImportResult { AccountId = accountId });
	}
}
