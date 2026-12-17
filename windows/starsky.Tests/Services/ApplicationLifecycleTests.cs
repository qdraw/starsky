using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using starsky.Tests.Helpers;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class ApplicationLifecycleTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Reports synchronously; <see cref="Progress{T}"/> would post to the thread pool in tests.</summary>
    private sealed class SyncProgress : IProgress<string>
    {
        public List<string> Messages { get; } = [];
        public void Report(string value) => Messages.Add(value);
    }

    private sealed record Sut(
        ApplicationLifecycle Lifecycle,
        FakeBackendService Backend,
        FakeFileWatcherService Watcher,
        FakeMountWatcherLifecycle Mount,
        FakeWindowManager Windows);

    private static Sut Create(Action<DesktopSettings>? configure = null)
    {
        var backend = new FakeBackendService();
        var watcher = new FakeFileWatcherService();
        var mount = new FakeMountWatcherLifecycle();
        var windows = new FakeWindowManager();
        var lifecycle = new ApplicationLifecycle(
            TestSettings.Create(configure), backend, watcher, mount, windows,
            NullLogger<ApplicationLifecycle>.Instance);
        return new Sut(lifecycle, backend, watcher, mount, windows);
    }

    [TestMethod]
    public async Task Start_LocalMode_StartsBackendOnFreePortAndOpensWindows()
    {
        var sut = Create();
        var progress = new SyncProgress();

        var result = await sut.Lifecycle.StartAsync(progress);

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(sut.Backend.StartedPort);
        Assert.AreEqual(sut.Backend.StartedPort, sut.Backend.ReadyPort);
        Assert.AreEqual(sut.Backend.StartedPort, sut.Windows.LocalPort);
        Assert.AreEqual(1, sut.Watcher.StartCount);
        Assert.AreEqual(1, sut.Mount.StartupCount);
        Assert.AreEqual(1, sut.Windows.RestoreCount);
        Assert.AreSequenceEqual(["Starting backend…", "Opening Starsky…"], progress.Messages);
    }

    [TestMethod]
    public async Task Start_LocalMode_BackendFailsToStart_ReportsFailureAndOpensNoWindows()
    {
        var sut = Create();
        sut.Backend.StartException = new FileNotFoundException("backend missing");

        var result = await sut.Lifecycle.StartAsync(new SyncProgress());

        Assert.IsFalse(result.Success);
        Assert.AreEqual("Startup failed:\nbackend missing", result.Error);
        Assert.AreEqual(0, sut.Windows.RestoreCount);
        Assert.AreEqual(0, sut.Watcher.StartCount);
    }

    [TestMethod]
    public async Task Start_LocalMode_BackendNeverReady_ReportsFailure()
    {
        var sut = Create();
        sut.Backend.ReadyException = new TimeoutException("not ready");

        var result = await sut.Lifecycle.StartAsync(new SyncProgress());

        Assert.IsFalse(result.Success);
        Assert.Contains("not ready", result.Error!);
        Assert.AreEqual(0, sut.Windows.RestoreCount);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public async Task Start_RemoteModeWithoutUrl_FailsWithoutStartingAnything(string url)
    {
        var sut = Create(s =>
        {
            s.Mode = RuntimeMode.Remote;
            s.RemoteBaseUrl = url;
        });

        var result = await sut.Lifecycle.StartAsync(new SyncProgress());

        Assert.IsFalse(result.Success);
        Assert.Contains("No remote server URL configured.", result.Error!);
        Assert.IsNull(sut.Backend.StartedPort);
        Assert.AreEqual(0, sut.Watcher.StartCount);
        Assert.AreEqual(0, sut.Windows.RestoreCount);
    }

    [TestMethod]
    public async Task Start_RemoteModeWithUrl_SkipsBackendAndOpensWindows()
    {
        var sut = Create(s =>
        {
            s.Mode = RuntimeMode.Remote;
            s.RemoteBaseUrl = "https://photos.example.com";
        });

        var result = await sut.Lifecycle.StartAsync(new SyncProgress());

        Assert.IsTrue(result.Success);
        Assert.IsNull(sut.Backend.StartedPort);
        Assert.IsNull(sut.Windows.LocalPort);
        Assert.AreEqual(1, sut.Watcher.StartCount);
        Assert.AreEqual(1, sut.Windows.RestoreCount);
    }

    [TestMethod]
    public async Task Stop_ShutsEverythingDown()
    {
        var sut = Create();

        await sut.Lifecycle.StopAsync();

        Assert.AreEqual(1, sut.Mount.ShutdownCount);
        Assert.AreEqual(1, sut.Watcher.StopCount);
        Assert.AreEqual(1, sut.Windows.CloseAllCount);
        Assert.AreEqual(1, sut.Backend.StopCount);
    }

    /// <summary>A context that accepts work but never runs it, like a UI thread blocked in OnExit.</summary>
    private sealed class BlockedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    [TestMethod]
    public void Stop_CompletesEvenWhenCallerThreadIsBlocked()
    {
        var sut = Create();
        sut.Backend.YieldOnStop = true;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new BlockedContext());
        try
        {
            var task = sut.Lifecycle.StopAsync();

            Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5), TestContext.CancellationToken), "StopAsync must not depend on the calling context");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.AreEqual(1, sut.Backend.StopCount);
    }
}
