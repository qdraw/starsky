using System.Text.Json;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.injection;
using starsky.foundation.platform.Models;
using starsky.foundation.worker.Interfaces;

namespace starsky.feature.mailimport.Services;

[Service(typeof(IBackgroundJobHandler), InjectionLifetime = InjectionLifetime.Scoped)]
public sealed class MailImportBackgroundJobHandler(IMailImportService mailImportService)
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
			await mailImportService.SyncAllAsync(MailImportTriggerType.Manual,
				cancellationToken);
			return;
		}

		await mailImportService.SyncAsync(payload.AccountId, MailImportTriggerType.Manual,
			cancellationToken);
	}
}

public sealed class MailImportBackgroundPayload
{
	/// <summary>
	///     Empty is all enabled accounts
	/// </summary>
	public string? AccountId { get; set; }
}
