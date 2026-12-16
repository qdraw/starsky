using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using starsky.foundation.injection;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.sync.WatcherHelpers;
using starsky.foundation.sync.WatcherInterfaces;

[assembly: InternalsVisibleTo("starskytest")]

namespace starsky.foundation.sync.WatcherServices;

/// <summary>
///     Service is created only once, and used everywhere
/// </summary>
[Service(typeof(IDiskWatcher), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class DiskWatcher : IDiskWatcher, IDisposable
{
	private readonly IQueueProcessor _queueProcessor;
	private readonly IWebLogger _webLogger;
	private IFileSystemWatcherWrapper _fileSystemWatcherWrapper;
	private readonly List<IFileSystemWatcherWrapper> _additionalWatchers = [];

	/// <summary>
	///     The watchers after the first one; replaceable so a test can raise its events
	/// </summary>
	internal Func<IFileSystemWatcherWrapper> CreateAdditionalWatcher { get; set; } =
		() => new BufferingFileSystemWatcher();
	private bool _primaryWatcherConfigured;
	private string _primaryTenantId = TenantIdHelper.DefaultTenantId;
	private readonly HashSet<string> _watchedPaths = new(StringComparer.OrdinalIgnoreCase);
	private readonly Lock _watchLock = new();

	public DiskWatcher(IFileSystemWatcherWrapper fileSystemWatcherWrapper,
		IServiceScopeFactory scopeFactory)
	{
		_fileSystemWatcherWrapper = fileSystemWatcherWrapper;
		// Short-lived scope, disposed right away, so it is not kept alive by this singleton.
		// Safe because IWebLogger is a singleton owned by the root container;
		// a scoped service resolved here would be disposed with the scope.
		using var scope = scopeFactory.CreateScope();
		_webLogger = scope.ServiceProvider.GetRequiredService<IWebLogger>();
		_queueProcessor = new QueueProcessor(scopeFactory);
	}

	internal DiskWatcher(
		IFileSystemWatcherWrapper fileSystemWatcherWrapper,
		IWebLogger logger, IQueueProcessor queueProcessor)
	{
		_fileSystemWatcherWrapper = fileSystemWatcherWrapper;
		_webLogger = logger;
		_queueProcessor = queueProcessor;
	}

	/// <summary>
	///     @see: https://docs.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher?view=netcore-3.1
	/// </summary>
	public void Watcher(string fullFilePath)
	{
		Watcher(fullFilePath, TenantIdHelper.DefaultTenantId);
	}

	public void Watcher(string fullFilePath, string tenantId)
	{
		if ( !Directory.Exists(fullFilePath) )
		{
			// not remembered as watched: a folder that appears later is started by the next
			// reconcile of the tenants
			_webLogger.LogError(
				$"[DiskWatcher] FAIL can't find directory: {fullFilePath} so watcher is not started");
			return;
		}

		lock ( _watchLock )
		{
			// a folder is watched once; the tenants are reconciled regularly
			if ( !_watchedPaths.Add(fullFilePath) )
			{
				return;
			}
		}

		if ( !_primaryWatcherConfigured )
		{
			_primaryWatcherConfigured = true;
			_primaryTenantId = tenantId;
			_webLogger.LogInformation($"[DiskWatcher] started {fullFilePath}{DateTimeDebug()}");
			ConfigureWatcher(_fileSystemWatcherWrapper, fullFilePath, isPrimary: true, tenantId);
		}
		else
		{
			_webLogger.LogInformation(
				$"[DiskWatcher] started mapped path {fullFilePath}{DateTimeDebug()}");
			var wrapper = CreateAdditionalWatcher();
			_additionalWatchers.Add(wrapper);
			ConfigureWatcher(wrapper, fullFilePath, isPrimary: false, tenantId);
		}
	}

	private void ConfigureWatcher(IFileSystemWatcherWrapper wrapper, string fullFilePath,
		bool isPrimary, string tenantId)
	{
		wrapper.Path = fullFilePath;
		wrapper.Filter = "*";
		wrapper.IncludeSubdirectories = true;
		wrapper.NotifyFilter = NotifyFilters.FileName
							   | NotifyFilters.DirectoryName
							   | NotifyFilters.Size
							   | NotifyFilters.LastWrite;

		// handle many file system events quickly
		wrapper.InternalBufferSize = 64 * 1024; // 64 KB - default = 4096 / 4 KB

		// the events come from the file system, not from a request: the watcher knows the tenant
		wrapper.Created += (_, e) => OnChanged(e, tenantId);
		wrapper.Changed += (_, e) => OnChanged(e, tenantId);
		wrapper.Deleted += (_, e) => OnChanged(e, tenantId);
		wrapper.Renamed += (_, e) => OnRenamed(e, tenantId);
		wrapper.Error += isPrimary ? OnError : (_, e) =>
			_webLogger.LogError(e.GetException(),
				$"[DiskWatcher] Error on mapped path {fullFilePath}{DateTimeDebug()}");

		wrapper.EnableRaisingEvents = true;
	}

	public void Dispose()
	{
		_fileSystemWatcherWrapper.EnableRaisingEvents = false;
		_fileSystemWatcherWrapper.Dispose();
		foreach ( var w in _additionalWatchers )
		{
			w.EnableRaisingEvents = false;
			w.Dispose();
		}
	}

	private void OnError(object source, ErrorEventArgs e)
	{
		//  Show that an error has been detected.
		_webLogger.LogError(e.GetException(),
			"[DiskWatcher] The FileSystemWatcher has an error (catch-ed) - next: retry " +
			$"{DateTimeDebug()}");
		_webLogger.LogError("[DiskWatcher] (catch-ed) " + e.GetException().Message);

		//  Give more information if the error is due to an internal buffer overflow.
		if ( e.GetException().GetType() == typeof(InternalBufferOverflowException) )
		{
			//  This can happen if Windows is reporting many file system events quickly 
			//  and internal buffer of the  FileSystemWatcher is not large enough to handle this
			//  rate of events. The InternalBufferOverflowException error informs the application
			//  that some of the file system events are being lost.
			_webLogger.LogError(e.GetException(),
				"[DiskWatcher] The file system watcher experienced an internal buffer overflow ");
		}

		// when test dont retry
		if ( e.GetException().Message == "test" )
		{
			return;
		}

		// When fail it should try it again
		Retry(new BufferingFileSystemWatcher(_fileSystemWatcherWrapper.Path));
	}

	/// <summary>
	///     @see: https://www.codeguru.com/dotnet/filesystemwatcher%EF%BF%BDwhy-does-it-stop-working/
	/// </summary>
	internal bool Retry(IFileSystemWatcherWrapper fileSystemWatcherWrapper,
		int numberOfTries = 20, int milliSecondsTimeout = 5000)
	{
		_webLogger.LogInformation("[DiskWatcher] next retry " +
								  $"{DateTimeDebug()}");
		var path = _fileSystemWatcherWrapper.Path;

		_fileSystemWatcherWrapper.Dispose();
		_fileSystemWatcherWrapper = fileSystemWatcherWrapper;

		var i = 0;
		while ( !_fileSystemWatcherWrapper.EnableRaisingEvents && i < numberOfTries )
		{
			try
			{
				if ( !Directory.Exists(path) )
				{
					throw new DirectoryNotFoundException(
						$"[DiskWatcher] FAIL can't find directory: {path} so watcher is not started");
				}

				// Reconfigure the wrapper that was just swapped in above as the primary
				// watcher. Do NOT call Watcher(path) here: since _primaryWatcherConfigured
				// is already true, that would spawn yet another BufferingFileSystemWatcher
				// into _additionalWatchers on every retry instead of re-arming this one.
				ConfigureWatcher(_fileSystemWatcherWrapper, path, isPrimary: true, _primaryTenantId);
				if ( _fileSystemWatcherWrapper.EnableRaisingEvents )
				{
					_webLogger.LogInformation("[DiskWatcher] I'm Back!");
				}

				return true;
			}
			catch
			{
				_webLogger.LogInformation(
					$"[DiskWatcher] next retry {i} - wait for {milliSecondsTimeout}ms");
				// Sleep for a bit; otherwise, it takes a bit of
				// processor time
				Thread.Sleep(milliSecondsTimeout);
				i++;
			}
		}

		_webLogger.LogError($"[DiskWatcher] Failed after {i} times - so stop trying");
		return false;
	}

	private static string DateTimeDebug()
	{
		return ": " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss",
			CultureInfo.InvariantCulture);
	}

	// Define the event handlers.

	/// <summary>
	///     Specify what is done when a file is changed. e.FullPath
	/// </summary>
	/// <param name="source"></param>
	/// <param name="e"></param>
	internal void OnChanged(object source, FileSystemEventArgs e)
	{
		OnChanged(e, TenantIdHelper.DefaultTenantId);
	}

	internal void OnChanged(FileSystemEventArgs e, string tenantId)
	{
		if ( e.FullPath.EndsWith(".tmp") ||
			 !ExtensionRolesHelper.IsExtensionSyncSupported(e.FullPath) )
		{
			return;
		}

		_webLogger.LogDebug($"[DiskWatcher] " +
							$"{e.FullPath} OnChanged ChangeType is: {e.ChangeType} " +
							DateTimeDebug());

		QueueAsTenant(tenantId, () => _queueProcessor.QueueJob(e.FullPath, null, e.ChangeType));
		// Specify what is done when a file is changed, created, or deleted.
	}

	/// <summary>
	///     The queued job takes the tenant of the current flow: set it for this call only
	/// </summary>
	private static void QueueAsTenant(string tenantId, Func<Task> queueJob)
	{
		TenantAmbient.Set(tenantId);
		try
		{
			queueJob().ConfigureAwait(false);
		}
		finally
		{
			TenantAmbient.Reset();
		}
	}

	private static FileAttributes? GetFileAttributes(string fullPath)
	{
		try
		{
			return File.GetAttributes(fullPath);
		}
		catch ( Exception )
		{
			return null;
		}
	}

	/// <summary>
	///     Specify what is done when a file is renamed. e.OldFullPath to e.FullPath
	/// </summary>
	/// <param name="source">object source (ignored)</param>
	/// <param name="e">arguments</param>
	internal void OnRenamed(object source, RenamedEventArgs e)
	{
		OnRenamed(e, TenantIdHelper.DefaultTenantId);
	}

	internal void OnRenamed(RenamedEventArgs e, string tenantId)
	{
		_webLogger.LogInformation($"[DiskWatcher] {e.OldFullPath} OnRenamed to: {e.FullPath}" +
								  DateTimeDebug());

		var fileAttributes = GetFileAttributes(e.FullPath);
		var isDirectory = fileAttributes == FileAttributes.Directory;

		var isOldFullPathTempFile =
			e.OldFullPath.Contains(Path.DirectorySeparatorChar + "tmp.{")
			|| e.OldFullPath.EndsWith(".tmp");
		var isNewFullPathTempFile = e.FullPath.Contains(Path.DirectorySeparatorChar + "tmp.{")
									|| e.FullPath.EndsWith(".tmp");
		if ( !isDirectory && isOldFullPathTempFile )
		{
			QueueAsTenant(tenantId,
				() => _queueProcessor.QueueJob(e.FullPath, null, WatcherChangeTypes.Created));
			return;
		}

		if ( !isDirectory && isNewFullPathTempFile )
		{
			return;
		}

		QueueAsTenant(tenantId,
			() => _queueProcessor.QueueJob(e.OldFullPath, e.FullPath, WatcherChangeTypes.Renamed));
	}
}
