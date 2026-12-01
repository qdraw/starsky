using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class UpdateCheckSchedulerTests
{
    public TestContext TestContext { get; set; } = null!;

    private static (UpdateCheckScheduler Scheduler, FakeUpdateService Updates, FakeDialogService Dialogs) Create()
    {
        var updates = new FakeUpdateService();
        var dialogs = new FakeDialogService();
        return (new UpdateCheckScheduler(updates, dialogs, NullLogger<UpdateCheckScheduler>.Instance),
            updates, dialogs);
    }

    [TestMethod]
    public async Task Run_UpdateAvailable_ShowsUpdateDialog()
    {
        var (scheduler, updates, dialogs) = Create();
        updates.CheckResult = true;

        await scheduler.RunAsync(TimeSpan.Zero);

        Assert.AreEqual(1, updates.CheckCount);
        Assert.AreEqual(1, dialogs.UpdateCount);
    }

    [TestMethod]
    public async Task Run_NoUpdate_ShowsNothing()
    {
        var (scheduler, updates, dialogs) = Create();

        await scheduler.RunAsync(TimeSpan.Zero);

        Assert.AreEqual(1, updates.CheckCount);
        Assert.AreEqual(0, dialogs.UpdateCount);
    }

    [TestMethod]
    public async Task Run_CheckThrows_IsSwallowed()
    {
        var (scheduler, updates, dialogs) = Create();
        updates.CheckException = new InvalidOperationException("offline");

        await scheduler.RunAsync(TimeSpan.Zero);

        Assert.AreEqual(0, dialogs.UpdateCount);
    }

    [TestMethod]
    public async Task ScheduleStartupCheck_RunsInBackground()
    {
        var (scheduler, updates, dialogs) = Create();
        updates.CheckResult = true;

        scheduler.ScheduleStartupCheck(TimeSpan.Zero);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (dialogs.UpdateCount == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.CancellationToken);
        }

        Assert.AreEqual(1, dialogs.UpdateCount);
    }
}
