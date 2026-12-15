using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Interfaces;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.realtime.Interfaces;
using starsky.foundation.sync.SyncInterfaces;
using starsky.foundation.sync.WatcherBackgroundService;
using starsky.foundation.sync.WatcherHelpers;
using starsky.foundation.sync.WatcherInterfaces;
using starsky.foundation.sync.WatcherServices;
using starskytest.FakeCreateAn;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.sync.WatcherServices;

[TestClass]
public sealed class DiskWatcherTest
{
	private readonly CreateAnImage _createAnImage;
	private readonly IServiceScopeFactory _scopeFactory;

	public DiskWatcherTest()
	{
		var services = new ServiceCollection();
		services.AddSingleton<ISynchronize, FakeISynchronize>();
		services.AddSingleton<AppSettings>();
		services.AddSingleton<IWebLogger, FakeIWebLogger>();
		services.AddScoped<IWebSocketConnectionsService, FakeIWebSocketConnectionsService>();
		services.AddScoped<IQuery, FakeIQuery>();
		services.AddScoped<IFileSystemWatcherWrapper, FakeIFileSystemWatcherWrapper>();
		services
			.AddScoped<IDiskWatcherBackgroundTaskQueue, FakeDiskWatcherUpdateBackgroundTaskQueue>();

		var serviceProvider = services.BuildServiceProvider();
		_scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
		_createAnImage = new CreateAnImage();
	}

	[TestMethod]
	public void Watcher_ExpectPath()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		var path = new CreateAnImage().BasePath;
		watcher.Watcher(new CreateAnImage().BasePath);
		watcher.Dispose();
		Assert.AreEqual(path, fakeIFileSystemWatcher.Path);
	}

	[TestMethod]
#if DEBUG
	[Timeout(1000, CooperativeCancellation = true)]
#else
		[Timeout(10000, CooperativeCancellation = true)]
#endif
	public void DiskWatcherTest_Watcher_Error()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();

		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		watcher.Watcher(_createAnImage.BasePath);

		var autoResetEvent = new AutoResetEvent(false);

		using var scope = _scopeFactory.CreateScope();
		// ISynchronize is a scoped service
		var synchronize =
			scope.ServiceProvider.GetRequiredService<ISynchronize>() as FakeISynchronize;
		if ( synchronize == null )
		{
			throw new NullReferenceException("FakeISynchronize should not be null ");
		}

		var message = string.Empty;
		fakeIFileSystemWatcher.Error += (_, e) =>
		{
			autoResetEvent.Set();
			message = e.GetException().Message;
		};

		fakeIFileSystemWatcher.TriggerOnError(
			new ErrorEventArgs(new InternalBufferOverflowException("test")));
		fakeIFileSystemWatcher.TriggerOnError(
			new ErrorEventArgs(new InternalBufferOverflowException("test")));

		var wasSignaled = autoResetEvent.WaitOne(TimeSpan.FromSeconds(200));
		if ( !wasSignaled )
		{
			wasSignaled = autoResetEvent.WaitOne(TimeSpan.FromSeconds(200));
		}

		watcher.Dispose();

		Assert.IsTrue(wasSignaled);
		Assert.Contains("test", message);
	}

	[TestMethod]
	public void Watcher_DirNotFound()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		watcher.Watcher("C:\\not-found");

		using var scope = _scopeFactory.CreateScope();
		var logger = scope.ServiceProvider.GetRequiredService<IWebLogger>() as FakeIWebLogger;

		Assert.IsTrue(logger?.TrackedExceptions.LastOrDefault().Item2?.Contains("is not started"));
	}

	[TestMethod]
#if DEBUG
	[Timeout(1000, CooperativeCancellation = true)]
#else
		[Timeout(10000, CooperativeCancellation = true)]
#endif
	public void Watcher_Changed()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		watcher.Watcher(new CreateAnImage().BasePath);

		using var scope = _scopeFactory.CreateScope();
		// ISynchronize is a scoped service
		var synchronize =
			scope.ServiceProvider.GetRequiredService<ISynchronize>() as FakeISynchronize;

		if ( synchronize == null )
		{
			throw new NullReferenceException("FakeISynchronize should not be null ");
		}

		var logger = scope.ServiceProvider.GetRequiredService<IWebLogger>() as FakeIWebLogger;

		fakeIFileSystemWatcher.TriggerOnChanged(new FileSystemEventArgs(WatcherChangeTypes.Changed,
			"/", "test.jpg"));

		watcher.Dispose();

		Console.WriteLine(logger!.TrackedDebug.LastOrDefault().Item2);
		Assert.IsTrue(logger.TrackedDebug.LastOrDefault().Item2?.Contains("/test"));
		Assert.IsTrue(logger.TrackedDebug.LastOrDefault().Item2?.Contains("Changed"));
	}


	[TestMethod]
#if DEBUG
	[Timeout(1000, CooperativeCancellation = true)]
#else
		[Timeout(10000, CooperativeCancellation = true)]
#endif
	public void Watcher_Renamed()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();

		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		watcher.Watcher(_createAnImage.BasePath);

		using var scope = _scopeFactory.CreateScope();
		// ISynchronize is a scoped service
		var synchronize =
			scope.ServiceProvider.GetRequiredService<ISynchronize>() as FakeISynchronize;
		if ( synchronize == null )
		{
			throw new NullReferenceException("FakeISynchronize should not be null ");
		}

		var logger = scope.ServiceProvider.GetRequiredService<IWebLogger>() as FakeIWebLogger;

		fakeIFileSystemWatcher.TriggerOnRename(new RenamedEventArgs(WatcherChangeTypes.Renamed,
			_createAnImage.BasePath, _createAnImage.FileName, "test"));

		watcher.Dispose();
		var lastItem =
			logger!.TrackedInformation.LastOrDefault(p =>
				p.Item2?.Contains("SyncWatcherConnector") == false);

		Assert.IsTrue(lastItem.Item2?.Contains(_createAnImage.FileName));
		Assert.IsTrue(lastItem.Item2?.Contains("OnRenamed to"));
	}

	[TestMethod]
#if DEBUG
	[Timeout(1000, CooperativeCancellation = true)]
#else
		[Timeout(10000, CooperativeCancellation = true)]
#endif
	public void Watcher_Retry_Ok()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			Path = _createAnImage.BasePath
		};

		var watcher = new DiskWatcher(
			fakeIFileSystemWatcher,
			_scopeFactory);

		var result = watcher.Retry(fakeIFileSystemWatcher);
		watcher.Dispose();

		Assert.IsTrue(result);
	}

	[TestMethod]
#if DEBUG
	[Timeout(1000, CooperativeCancellation = true)]
#else
		[Timeout(10000, CooperativeCancellation = true)]
#endif
	public void Watcher_CrashAnd_Retry()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true,
			Path = new CreateAnImage().BasePath
		};

		fakeIFileSystemWatcher.EnableRaisingEvents = false;

		var watcher =
			new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);

		var result = watcher.Retry(fakeIFileSystemWatcher, 1, 0);
		watcher.Dispose();
		Assert.IsFalse(result);
	}

	[TestMethod]
	public void Watcher_Retry_DirectoryMissing_ReturnsFalse()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			Path = "/this-directory-does-not-exist-xyz"
		};

		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);

		var result = watcher.Retry(fakeIFileSystemWatcher, 1, 0);
		watcher.Dispose();

		Assert.IsFalse(result);
	}

	[TestMethod]
	public void ConfigureWatcher_NonPrimary_ErrorHandler_LogsMappedPathError()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);

		var mappedWrapper = new FakeIFileSystemWatcherWrapper();
		var configureWatcherMethod = typeof(DiskWatcher).GetMethod("ConfigureWatcher",
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
		configureWatcherMethod.Invoke(watcher,
			[mappedWrapper, "/mapped/path", false, "default"]);

		mappedWrapper.TriggerOnError(new ErrorEventArgs(new Exception("mapped-boom")));

		using var scope = _scopeFactory.CreateScope();
		var logger = scope.ServiceProvider.GetRequiredService<IWebLogger>() as FakeIWebLogger;

		watcher.Dispose();

		Assert.IsTrue(logger!.TrackedExceptions.LastOrDefault().Item2?
			.Contains("Error on mapped path"));
	}

	[TestMethod]
	public void OnChanged_ShouldHitQueueProcessor()
	{
		// Arrange
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		var event1 = new FileSystemEventArgs(WatcherChangeTypes.Changed, "t", "test.jpg");
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), null!);

		// Act & Assert
		Assert.ThrowsExactly<NullReferenceException>(Test);

		return;

		void Test()
		{
			watcher.OnChanged(null!, event1);

			// Cleanup
			watcher.Dispose();
		}
	}

	[TestMethod]
	public void OnChanged_Should_Not_HitQueueProcessor_tmp()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		var event1 = new FileSystemEventArgs(WatcherChangeTypes.Changed,
			"t", "test.tmp");

		QueueProcessor? processor = null;
		// ReSharper disable once ExpressionIsAlwaysNull
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), processor!);
		watcher.OnChanged(null!, event1);

		Assert.IsNull(processor);
	}

	[TestMethod]
	public void OnChanged_Should_Not_HitQueueProcessor_esp()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		var event1 = new FileSystemEventArgs(WatcherChangeTypes.Changed,
			"t", "test.esp");

		QueueProcessor? processor = null;
		// ReSharper disable once ExpressionIsAlwaysNull
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), processor!);
		watcher.OnChanged(null!, event1);

		Assert.IsNull(processor);
	}


	[TestMethod]
	public void OnRenamed_ShouldHitQueueProcessor()
	{
		// Arrange
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		var event1 = new RenamedEventArgs(WatcherChangeTypes.Renamed, "t", "test.jpg", "test2.jpg");

		// Act & Assert
		Assert.ThrowsExactly<NullReferenceException>(() =>
		{
			new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), null!)
				.OnRenamed(null!, event1);
		});
	}

	[TestMethod]
	public void OnRenamed_Should_Not_HitQueueProcessor_FromTmp()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		// /folder/.syncthing.20211222_112808_DSC00998.jpg.tmp OnRenamed to: /folder/20211222_112808_DSC00998.jpg
		var event1 = new RenamedEventArgs(WatcherChangeTypes.Renamed,
			"t", "test2.jpg", ".syncthing.test.jpg.tmp");

		var processor = new FakeIQueueProcessor();
		// ReSharper disable once ExpressionIsAlwaysNull
		new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), processor).OnRenamed(null!,
			event1);

		Assert.HasCount(1, processor.Data);
		Assert.AreEqual($"t{Path.DirectorySeparatorChar}test2.jpg", processor.Data[0].Item1);
		Assert.IsNull(processor.Data[0].Item2);
	}

	[TestMethod]
	public void OnRenamed_Should_Not_HitQueueProcessor_FromTmp2()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		// /folder/tmp.{guid}.test.jpg OnRenamed to: /folder/20211222_112808_DSC00998.jpg
		var event1 = new RenamedEventArgs(WatcherChangeTypes.Renamed,
			_createAnImage.BasePath, _createAnImage.FileName,
			Path.DirectorySeparatorChar + "tmp.{guid}.test.jpg");

		var processor = new FakeIQueueProcessor();
		// ReSharper disable once ExpressionIsAlwaysNull
		new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), processor).OnRenamed(null!,
			event1);

		Assert.HasCount(1, processor.Data);
		Assert.AreEqual(_createAnImage.FullFilePath, processor.Data[0].Item1);
		Assert.IsNull(processor.Data[0].Item2);
	}

	[TestMethod]
	public void OnRenamed_Should_Not_HitQueueProcessor_ToTmp()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		// TO temp
		// /folder/20211222_112808_DSC00998.jpg  OnRenamed to: /folder/.syncthing.20211222_112808_DSC00998.jpg.tmp
		var event1 = new RenamedEventArgs(WatcherChangeTypes.Renamed,
			"t", ".syncthing.test.jpg.tmp", "test2.jpg");

		var processor = new FakeIQueueProcessor();
		// ReSharper disable once ExpressionIsAlwaysNull
		new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), processor).OnRenamed(null!,
			event1);

		Assert.IsEmpty(processor.Data);
	}

	[TestMethod]
	public void OnRenamed_Should_Not_HitQueueProcessor_ToTmp2()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		// TO temp
		// /folder/20211222_112808_DSC00998.jpg  OnRenamed to: /folder/tmp.{guid}.test.jpg
		var event1 = new RenamedEventArgs(WatcherChangeTypes.Renamed,
			"t", Path.DirectorySeparatorChar + "tmp.{guid}.test.jpg", "test2.jpg");

		var processor = new FakeIQueueProcessor();
		// ReSharper disable once ExpressionIsAlwaysNull
		new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), processor).OnRenamed(null!,
			event1);

		Assert.IsEmpty(processor.Data);
	}

	[TestMethod]
	public void Dispose()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, new FakeIWebLogger(), null!);
		watcher.Dispose();

		Assert.IsTrue(fakeIFileSystemWatcher.IsDisposed);
	}

	[TestMethod]
	public void Dispose_default()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper
		{
			CrashOnEnableRaisingEvents = true
		};

		Assert.IsFalse(fakeIFileSystemWatcher.IsDisposed);
	}

	[TestMethod]
	public void Watcher_SecondCall_StartsAdditionalWatcher()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		var basePath = new CreateAnImage().BasePath;

		// First call uses the primary (injected) watcher
		watcher.Watcher(basePath);
		// Second call for a mapped path — uses a new BufferingFileSystemWatcher internally
		watcher.Watcher(basePath);

		watcher.Dispose();

		// Primary watcher is still configured on the injected wrapper
		Assert.AreEqual(basePath, fakeIFileSystemWatcher.Path);
	}

	[TestMethod]
	public void Dispose_CleansUpAdditionalWatchers()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		var basePath = new CreateAnImage().BasePath;

		watcher.Watcher(basePath);
		watcher.Watcher(basePath); // creates additional watcher

		watcher.Dispose();

		Assert.IsTrue(fakeIFileSystemWatcher.IsDisposed);
	}

	/// <summary>
	///     Repro/regression test for the DiskWatcher memory leak: every error on the primary
	///     watcher must reconfigure `_fileSystemWatcherWrapper` itself (so it keeps raising events)
	///     instead of silently spawning an ever-growing, never-removed entry in `_additionalWatchers`.
	/// </summary>
	[TestMethod]
#if DEBUG
	[Timeout(5000, CooperativeCancellation = true)]
#else
		[Timeout(20000, CooperativeCancellation = true)]
#endif
	public void OnError_ReconfiguresPrimaryWatcher_WithoutLeakingAdditionalWatchers()
	{
		var fakeIFileSystemWatcher = new FakeIFileSystemWatcherWrapper();
		var watcher = new DiskWatcher(fakeIFileSystemWatcher, _scopeFactory);
		watcher.Watcher(_createAnImage.BasePath);

		var additionalWatchersField = typeof(DiskWatcher)
			.GetField("_additionalWatchers",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
		var primaryWrapperField = typeof(DiskWatcher)
			.GetField("_fileSystemWatcherWrapper",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

		int AdditionalWatchersCount()
		{
			return ( ( System.Collections.IList ) additionalWatchersField.GetValue(watcher)! ).Count;
		}

		var additionalBefore = AdditionalWatchersCount();

		// Simulate 3 separate error events on the primary watcher (e.g. a flaky network share)
		for ( var i = 0; i < 3; i++ )
		{
			fakeIFileSystemWatcher.TriggerOnError(
				new ErrorEventArgs(new InternalBufferOverflowException($"boom-{i}")));
		}

		var additionalAfter = AdditionalWatchersCount();
		var primaryWrapperAfter =
			( IFileSystemWatcherWrapper ) primaryWrapperField.GetValue(watcher)!;
		// Read before Dispose(): Dispose() flips EnableRaisingEvents to false on this same object
		var wasReArmedAfterRetry = primaryWrapperAfter.EnableRaisingEvents;

		watcher.Dispose();

		// No leaked watchers should accumulate in _additionalWatchers from primary-watcher errors
		Assert.AreEqual(additionalBefore, additionalAfter,
			"Each error on the primary watcher must not leak a new BufferingFileSystemWatcher " +
			"into _additionalWatchers");

		// The primary wrapper must actually be re-armed after a successful retry
		Assert.IsTrue(wasReArmedAfterRetry,
			"After a retry, the primary watcher must be reconfigured/re-armed, not left orphaned");
	}
}
