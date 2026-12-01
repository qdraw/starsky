using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using starsky.Tests.Helpers;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class MountWatcherLifecyclePreferenceTests
{
    private static (MountWatcherLifecycle Lifecycle, SettingsService Settings, FakeMountWatcherService Fake) Create()
    {
        var settings = TestSettings.Create();
        var fake = new FakeMountWatcherService();
        return (new MountWatcherLifecycle(fake, settings, NullLogger<MountWatcherLifecycle>.Instance), settings, fake);
    }

    [TestMethod]
    public void GetStatus_ReturnsServiceStatus()
    {
        var (lifecycle, _, fake) = Create();
        fake.StatusResult = MountWatcherStatus.Running;

        Assert.AreEqual(MountWatcherStatus.Running, lifecycle.GetStatus());
    }

    [TestMethod]
    public async Task SetEnabled_True_Success_RemembersPreference()
    {
        var (lifecycle, settings, fake) = Create();

        var ok = await lifecycle.SetEnabledAsync(true);

        Assert.IsTrue(ok);
        Assert.IsTrue(fake.EnableCalled);
        Assert.IsTrue(settings.Current.MountWatcherEnabled);
    }

    [TestMethod]
    public async Task SetEnabled_True_Failure_LeavesPreferenceAlone()
    {
        var (lifecycle, settings, fake) = Create();
        fake.EnableResult = false;

        var ok = await lifecycle.SetEnabledAsync(true);

        Assert.IsFalse(ok);
        Assert.IsFalse(settings.Current.MountWatcherEnabled);
    }

    [TestMethod]
    public async Task SetEnabled_False_Success_ClearsPreference()
    {
        var (lifecycle, settings, fake) = Create();
        settings.Current.MountWatcherEnabled = true;

        var ok = await lifecycle.SetEnabledAsync(false);

        Assert.IsTrue(ok);
        Assert.IsTrue(fake.DisableCalled);
        Assert.IsFalse(settings.Current.MountWatcherEnabled);
    }

    [TestMethod]
    public async Task SetEnabled_False_Failure_KeepsPreference()
    {
        var (lifecycle, settings, fake) = Create();
        settings.Current.MountWatcherEnabled = true;
        fake.DisableResult = false;

        var ok = await lifecycle.SetEnabledAsync(false);

        Assert.IsFalse(ok);
        Assert.IsTrue(settings.Current.MountWatcherEnabled);
    }
}
