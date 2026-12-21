using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using starsky.feature.mailimport.Helpers;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.import.Interfaces;
using starsky.foundation.import.Models;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;

[assembly: InternalsVisibleTo("starskytest")]

namespace starsky.feature.mailimport.Services;

[Service(typeof(IMailImportService), InjectionLifetime = InjectionLifetime.Singleton)]
public class MailImportService(
	IServiceScopeFactory serviceScopeFactory,
	IMailImportClient mailClient,
	IWebLogger logger,
	AppSettings appSettings) : IMailImportService
{
	private readonly Dictionary<string, MailImportResult> _lastSyncResults = new();
	private readonly ConcurrentDictionary<string, SemaphoreSlim> _accountLocks = new();
	private readonly Lock _resultsLock = new();

	/// <summary>
	///     Attachments handled in this process; the import database covers restarts
	/// </summary>
	private readonly ConcurrentDictionary<string, DateTime> _processed = new();

	internal ConcurrentDictionary<string, DateTime> Processed => _processed;

	// account id to the tenant it imports into, while a sync of it runs
	private readonly ConcurrentDictionary<string, string> _runningTenants = new();

	// tenants with a SyncAll running: covers the gaps between the accounts of that batch
	private readonly ConcurrentDictionary<string, byte> _runningTenantBatches = new();

	public bool IsSyncInProgress => _accountLocks.Values.Any(l => l.CurrentCount == 0);

	public bool IsSyncInProgressForTenant(string tenantId)
	{
		return _runningTenantBatches.ContainsKey(tenantId) ||
		       _runningTenants.Values.Contains(tenantId);
	}

	public Dictionary<string, MailImportResult> GetLastSyncResults()
	{
		lock ( _resultsLock )
		{
			return new Dictionary<string, MailImportResult>(_lastSyncResults);
		}
	}

	public async Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		CancellationToken cancellationToken = default)
	{
		var results = new List<MailImportResult>();
		foreach ( var account in appSettings.MailImport?.GetEnabledAccounts() ?? [] )
		{
			results.Add(await SyncAsync(account.Id, triggerType, cancellationToken));
		}

		return results;
	}

	public async Task<List<MailImportResult>> SyncAllAsync(MailImportTriggerType triggerType,
		string tenantId, CancellationToken cancellationToken = default)
	{
		_runningTenantBatches[tenantId] = 0;
		try
		{
			var results = new List<MailImportResult>();
			foreach ( var account in appSettings.MailImport?.GetEnabledAccounts()
				         .Where(a => a.TenantId == tenantId) ?? [] )
			{
				results.Add(await SyncAsync(account.Id, triggerType, cancellationToken));
			}

			return results;
		}
		finally
		{
			_runningTenantBatches.TryRemove(tenantId, out _);
		}
	}

	public async Task<MailImportResult> SyncAsync(string accountId,
		MailImportTriggerType triggerType, CancellationToken cancellationToken = default)
	{
		var result = new MailImportResult
		{
			AccountId = accountId,
			StartTime = DateTime.UtcNow,
			TriggerType = triggerType
		};

		// locks, results and the processed keys are keyed by account id: an id used by more than
		// one account (of different tenants) would share them
		if ( appSettings.MailImport?.Accounts.Count(p => p.Id == accountId) > 1 )
		{
			return Skipped(result, $"Account id '{accountId}' is used more than once");
		}

		var account = appSettings.MailImport?.Accounts.FirstOrDefault(p => p.Id == accountId);
		if ( account == null )
		{
			return Skipped(result, $"Account '{accountId}' not found");
		}

		if ( !account.Enabled )
		{
			return Skipped(result, "Account is disabled");
		}

		if ( !TenantIdHelper.IsValid(account.TenantId) )
		{
			return Skipped(result, $"Tenant id '{account.TenantId}' is not valid");
		}

		// mark before waiting for the lock, so there is no gap for the tenant check
		_runningTenants[accountId] = account.TenantId;
		var accountLock = _accountLocks.GetOrAdd(accountId, _ => new SemaphoreSlim(1, 1));
		if ( !await accountLock.WaitAsync(0, CancellationToken.None) )
		{
			// the running sync of this account owns the entry, and removes it
			result.Errors.Add("Sync already in progress for this account");
			result.EndTime = DateTime.UtcNow;
			return result;
		}

		var previousTenant = TenantAmbient.Current;
		var tempFolder = Path.Combine(Path.GetTempPath(), "starsky-mail-import", accountId,
			Guid.NewGuid().ToString());
		try
		{
			await RunAsync(account, result, tempFolder, cancellationToken);
		}
		catch ( OperationCanceledException )
		{
			result.Errors.Add("Cancelled");
		}
		catch ( Exception ex )
		{
			// the message of mail libraries does not contain credentials
			logger.LogError(ex, $"[MailImportService] '{accountId}' failed: {ex.Message}");
			result.Errors.Add($"Mail import failed: {ex.Message}");
		}
		finally
		{
			DeleteFolder(tempFolder);
			_runningTenants.TryRemove(accountId, out _);
			TenantAmbient.Set(previousTenant);
			accountLock.Release();
		}

		result.EndTime = DateTime.UtcNow;
		lock ( _resultsLock )
		{
			_lastSyncResults[accountId] = result;
		}

		logger.LogInformation($"[MailImportService] '{accountId}' done: " +
							  $"{result.AttachmentsImportedSuccessfully} imported, " +
							  $"{result.AttachmentsSkipped} skipped, " +
							  $"{result.AttachmentsFailed} failed");
		return result;
	}

	private static MailImportResult Skipped(MailImportResult result, string error)
	{
		result.Errors.Add(error);
		result.SkippedNoInput = true;
		result.EndTime = DateTime.UtcNow;
		return result;
	}

	private async Task RunAsync(MailImportAccountSettings account, MailImportResult result,
		string tempFolder, CancellationToken cancellationToken)
	{
		logger.LogInformation($"[MailImportService] Checking mail for '{account.Id}'");

		// the files are imported into the tenant of the account: a plain scope is always the
		// default tenant
		using var scope = serviceScopeFactory.CreateTenantScope(account.TenantId);
		if ( scope.ServiceProvider.GetService<ITenantRegistry>()?.IsActive(account.TenantId) ==
		     false )
		{
			result.Errors.Add($"Tenant '{account.TenantId}' is not active");
			return;
		}

		TenantAmbient.Set(account.TenantId);
		var import = scope.ServiceProvider.GetRequiredService<IImport>();

		await using var session = await mailClient.OpenAsync(account, cancellationToken);
		var since = DateTime.UtcNow.AddHours(-Math.Max(1, account.LookbackHours));
		// mails older than the lookback window are never listed again
		foreach ( var (key, handledAt) in _processed )
		{
			if ( handledAt < since )
			{
				_processed.TryRemove(key, out _);
			}
		}

		var attachments = FilterExtensions(
			await session.ListAttachmentsAsync(since, cancellationToken), account);
		result.AttachmentsFound = attachments.Count;

		var index = 0;
		foreach ( var attachment in attachments )
		{
			cancellationToken.ThrowIfCancellationRequested();
			var processedKey = $"{account.Id}:{attachment.Key}";
			if ( _processed.ContainsKey(processedKey) )
			{
				result.AttachmentsSkipped++;
				continue;
			}

			var name = MailAttachmentFileNameHelper.Slugify(attachment.FileName);
			try
			{
				// own folder per attachment, names are not unique between mails
				var path = await session.DownloadAsync(attachment,
					Path.Combine(tempFolder, index++.ToString()), name, cancellationToken);
				await ImportAsync(import, account, result, path, name, processedKey);
			}
			catch ( Exception ex ) when ( ex is not OperationCanceledException )
			{
				logger.LogError(ex, $"[MailImportService] {name}: {ex.Message}");
				Failed(result, name, ex.Message);
			}
		}
	}

	internal static List<MailAttachment> FilterExtensions(List<MailAttachment> attachments,
		MailImportAccountSettings account)
	{
		if ( account.Extensions.Count == 0 )
		{
			return attachments;
		}

		// configuration binding can bypass the setter that trims the dots
		var extensions = account.Extensions.Select(e => e.TrimStart('.')).ToList();
		return attachments.Where(a => extensions.Contains(
			Path.GetExtension(a.FileName).TrimStart('.'),
			StringComparer.OrdinalIgnoreCase)).ToList();
	}

	private async Task ImportAsync(IImport import, MailImportAccountSettings account,
		MailImportResult result, string path, string name, string processedKey)
	{
		var importSettings = new ImportSettingsModel
		{
			DeleteAfter = true,
			IndexMode = true,
			RecursiveDirectory = false,
			Origin = account.Id
		};
		if ( !string.IsNullOrWhiteSpace(account.Structure) )
		{
			importSettings.Structure = account.Structure;
		}

		var importResult = await import.Importer([path], importSettings);
		var status = importResult.FirstOrDefault()?.Status;

		if ( importResult.Count != 0 && importResult.All(i => i.Status == ImportStatus.Ok) )
		{
			result.AttachmentsImportedSuccessfully++;
			result.SuccessfulFiles.Add(name);
			_processed[processedKey] = DateTime.UtcNow;
		}
		else if ( importResult.Count != 0 &&
				  importResult.All(i => i.Status == ImportStatus.IgnoredAlreadyImported) )
		{
			// the mail is rechecked every run within the lookback window
			result.AttachmentsSkipped++;
			_processed[processedKey] = DateTime.UtcNow;
		}
		else
		{
			Failed(result, name, $"Import status: {status?.ToString() ?? "Unknown"}");
		}
	}

	private static void Failed(MailImportResult result, string name, string error)
	{
		result.AttachmentsFailed++;
		result.FailedFiles.Add(name);
		result.Errors.Add($"{name}: {error}");
	}

	internal void DeleteFolder(string folder)
	{
		try
		{
			if ( Directory.Exists(folder) )
			{
				Directory.Delete(folder, true);
			}
		}
		catch ( Exception ex )
		{
			logger.LogError(ex, $"[MailImportService] cleanup failed: {ex.Message}");
		}
	}
}
