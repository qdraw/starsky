using System.Text.Json;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.injection;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.worker.Interfaces;

namespace starsky.feature.mailimport.Services;

[Service(typeof(IBackgroundJobHandler), InjectionLifetime = InjectionLifetime.Scoped)]
public sealed class MailImportBackgroundJobHandler(
	IMailImportService mailImportService,
	AppSettings appSettings)
	: IBackgroundJobHandler
{
	public const string MailImport = "MailImport.Sync.v1";

	public string JobType => MailImport;

	public async Task ExecuteAsync(string? payloadJson, CancellationToken cancellationToken)
	{
		var payload = string.IsNullOrWhiteSpace(payloadJson)
			? new MailImportBackgroundPayload()
			: JsonSerializer.Deserialize<MailImportBackgroundPayload>(payloadJson)
			  ?? new MailImportBackgroundPayload();

		if ( string.IsNullOrWhiteSpace(payload.AccountId) )
		{
			// the job runs as the tenant that queued it: only the accounts of that tenant
			await mailImportService.SyncAllAsync(MailImportTriggerType.Manual,
				TenantAmbient.Current, cancellationToken);
			return;
		}

		// a payload of another tenant's account is never run
		var account = appSettings.MailImport?.Accounts
			.FirstOrDefault(a => a.Id == payload.AccountId);
		if ( account != null && account.TenantId != TenantAmbient.Current )
		{
			return;
		}

		await mailImportService.SyncAsync(payload.AccountId, MailImportTriggerType.Manual,
			cancellationToken);
	}
}

public sealed class MailImportBackgroundPayload
{
	/// <summary>
	///     Empty is all enabled accounts of the tenant of the job
	/// </summary>
	public string? AccountId { get; set; }
}
