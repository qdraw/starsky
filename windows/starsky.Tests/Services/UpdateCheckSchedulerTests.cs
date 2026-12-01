using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class UpdateCheckSchedulerTests
{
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
}
