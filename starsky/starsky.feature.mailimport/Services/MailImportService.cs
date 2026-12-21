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

	public bool IsSyncInProgress => _accountLocks.Values.Any(l => l.CurrentCount == 0);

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

	public async Task<MailImportResult> SyncAsync(string accountId,
		MailImportTriggerType triggerType, CancellationToken cancellationToken = default)
	{
		var result = new MailImportResult
		{
			AccountId = accountId,
			StartTime = DateTime.UtcNow,
			TriggerType = triggerType
		};

		var account = appSettings.MailImport?.Accounts.FirstOrDefault(p => p.Id == accountId);
		if ( account == null )
		{
			return Skipped(result, $"Account '{accountId}' not found");
		}

		if ( !account.Enabled )
		{
			return Skipped(result, "Account is disabled");
		}

		var accountLock = _accountLocks.GetOrAdd(accountId, _ => new SemaphoreSlim(1, 1));
		if ( !await accountLock.WaitAsync(0, CancellationToken.None) )
		{
			result.Errors.Add("Sync already in progress for this account");
			result.EndTime = DateTime.UtcNow;
			return result;
		}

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

		using var scope = serviceScopeFactory.CreateScope();
		var import = scope.ServiceProvider.GetRequiredService<IImport>();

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
