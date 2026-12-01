using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using starsky.Tests.Helpers;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class WindowManagerTests
{
    private sealed record Sut(
        WindowManager Manager,
        SettingsService Settings,
        FakeMainWindowFactory Factory,
        FakeApplicationController App);

    private static Sut CreateManager(Action<DesktopSettings>? configure = null)
    {
        var settings = TestSettings.Create(configure);
        var factory = new FakeMainWindowFactory();
        var app = new FakeApplicationController();
        var manager = new WindowManager(
            new RoutePersistenceService(settings),
            new NavigationService(settings),
            factory,
            app,
            NullLogger<WindowManager>.Instance);
        return new Sut(manager, settings, factory, app);
    }

    [TestMethod]
    public void SetLocalPort_IsUsedForTheNextWindow()
    {
        var sut = CreateManager();

        sut.Manager.SetLocalPort(9999);
        sut.Manager.OpenMainWindow(null, null);

        Assert.AreEqual("http://localhost:9999", sut.Factory.Created.Single().Init.BaseUrl);
    }

    [TestMethod]
    public void IsTerminating_DefaultValue_IsFalse()
    {
        Assert.IsFalse(CreateManager().Manager.IsTerminating);
    }

    [TestMethod]
    public void CloseAll_WithNoWindows_KeepsSavedStateAndDoesNotShutDown()
    {
        var sut = CreateManager(s => s.Windows.Add(new SavedWindowState { Route = "?f=/kept" }));

        sut.Manager.CloseAll();

        // The last window already saved its state on closing; an empty snapshot must not replace it.
        Assert.AreEqual("?f=/kept", sut.Settings.Current.Windows.Single().Route);
        Assert.AreEqual(0, sut.App.ShutdownCount);
    }

    [TestMethod]
    public void CloseAll_SetsIsTerminating()
    {
        var sut = CreateManager();
        sut.Manager.CloseAll();
        Assert.IsTrue(sut.Manager.IsTerminating);
    }

    [TestMethod]
    public void ReopenAll_ResetsIsTerminating_AndOpensOneFreshWindow()
    {
        var sut = CreateManager();
        sut.Manager.CloseAll();

        sut.Manager.ReopenAll();

        Assert.IsFalse(sut.Manager.IsTerminating);
        Assert.HasCount(1, sut.Factory.Created);
        Assert.IsTrue(sut.Factory.Created[0].IsShown);
    }

    [TestMethod]
    public void ReloadAll_WithNoWindows_OpensNothing()
    {
        var sut = CreateManager();

        sut.Manager.ReloadAll();

        Assert.IsEmpty(sut.Factory.Created);
    }

    [TestMethod]
    public void ReloadAll_ReloadsEveryWindow()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow(null, null);
        sut.Manager.OpenMainWindow(null, null);

        sut.Manager.ReloadAll();

        Assert.IsTrue(sut.Factory.Created.All(w => w.ReloadCount == 1));
    }

    // ── OpenMainWindow ────────────────────────────────────────────────────────

    [TestMethod]
    public void OpenMainWindow_LocalMode_UsesLocalPortAsBaseUrl()
    {
        var sut = CreateManager();
        sut.Manager.SetLocalPort(5123);

        sut.Manager.OpenMainWindow("?f=/a", null);

        var window = sut.Factory.Created.Single();
        Assert.AreEqual("http://localhost:5123", window.Init.BaseUrl);
        Assert.AreEqual("?f=/a", window.Init.InitialRoute);
        Assert.IsTrue(window.IsShown);
    }

    [TestMethod]
    public void OpenMainWindow_RemoteMode_UsesRemoteUrl()
    {
        var sut = CreateManager(s =>
        {
            s.Mode = RuntimeMode.Remote;
            s.RemoteBaseUrl = "https://photos.example.com/";
        });

        sut.Manager.OpenMainWindow(null, null);

        Assert.AreEqual("https://photos.example.com", sut.Factory.Created.Single().Init.BaseUrl);
        Assert.AreEqual("?f=/", sut.Factory.Created.Single().Init.InitialRoute);
    }

    [TestMethod]
    public void OpenMainWindow_SecondWindow_IsOffsetFromFirst()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow(null, null);
        sut.Manager.OpenMainWindow(null, null);

        Assert.AreEqual(100, sut.Factory.Created[0].Init.Geometry.Left);
        Assert.AreEqual(124, sut.Factory.Created[1].Init.Geometry.Left);
    }

    // ── RestoreWindows ────────────────────────────────────────────────────────

    [TestMethod]
    public void RestoreWindows_NothingSaved_OpensDefaultWindow()
    {
        var sut = CreateManager();

        sut.Manager.RestoreWindows();

        Assert.AreEqual("?f=/", sut.Factory.Created.Single().Init.InitialRoute);
    }

    [TestMethod]
    public void RestoreWindows_OpensOneWindowPerSavedState()
    {
        var sut = CreateManager(s =>
        {
            s.Windows.Add(OnScreen());
            s.Windows[0].Route = "?f=/one";
            s.Windows.Add(OnScreen(left: 300));
            s.Windows[1].Route = "?f=/two";
        });

        sut.Manager.RestoreWindows();

        Assert.AreSequenceEqual(
            ["?f=/one", "?f=/two"],
            sut.Factory.Created.Select(w => w.Init.InitialRoute).ToArray());
    }

    // ── Closing / Closed ──────────────────────────────────────────────────────

    [TestMethod]
    public void Closing_LastWindow_KeepsItsStateForNextLaunch()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow("?f=/only", null);

        sut.Factory.Created[0].Close();

        Assert.AreEqual("?f=/only", sut.Settings.Current.Windows.Single().Route);
    }

    [TestMethod]
    public void Closing_NotLastWindow_ExcludesClosedWindowFromRestore()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow("?f=/first", null);
        sut.Manager.OpenMainWindow("?f=/second", null);

        sut.Factory.Created[0].Close();

        Assert.AreEqual("?f=/second", sut.Settings.Current.Windows.Single().Route);
        Assert.AreEqual(0, sut.App.ShutdownCount);
    }

    [TestMethod]
    public void Closed_LastWindow_ShutsDownApplication()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow(null, null);

        sut.Factory.Created[0].Close();

        Assert.AreEqual(1, sut.App.ShutdownCount);
    }

    [TestMethod]
    public void CloseAll_SavesAllWindowStates_AndDoesNotShutDownApplication()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow("?f=/one", null);
        sut.Manager.OpenMainWindow("?f=/two", null);

        sut.Manager.CloseAll();

        Assert.HasCount(2, sut.Settings.Current.Windows);
        Assert.AreEqual(0, sut.App.ShutdownCount);
    }

    [TestMethod]
    public void CloseAll_WindowThatFailsToClose_DoesNotStopOthers()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow(null, null);
        sut.Manager.OpenMainWindow(null, null);
        sut.Factory.Created[0].CloseThrows = true;

        sut.Manager.CloseAll();

        Assert.IsTrue(sut.Manager.IsTerminating);
    }

    [TestMethod]
    public void PersistCurrentState_SavesAllOpenWindows()
    {
        var sut = CreateManager();
        sut.Manager.OpenMainWindow("?f=/one", null);
        sut.Manager.OpenMainWindow("?f=/two", null);

        sut.Manager.PersistCurrentState();

        Assert.HasCount(2, sut.Settings.Current.Windows);
    }

    private static SavedWindowState OnScreen(double left = 200, double top = 200,
        double width = 1200, double height = 800, bool maximized = false) =>
        new() { Left = left, Top = top, Width = width, Height = height, IsMaximized = maximized };

    [TestMethod]
    public void IsOnScreen_NormalWindowOnScreen_ReturnsTrue()
    {
        Assert.IsTrue(WindowManager.IsOnScreen(OnScreen()));
    }

    [TestMethod]
    public void IsOnScreen_Maximized_AlwaysReturnsTrue()
    {
        // Maximized windows may have any stored position; WPF snaps to nearest screen.
        var offscreen = OnScreen(left: -99999, top: -99999, maximized: true);
        Assert.IsTrue(WindowManager.IsOnScreen(offscreen));
    }

    [TestMethod]
    public void IsOnScreen_WindowFarOffLeftEdge_ReturnsFalse()
    {
        var state = OnScreen(left: -5000, top: 200);
        Assert.IsFalse(WindowManager.IsOnScreen(state));
    }

    [TestMethod]
    public void IsOnScreen_WindowFarOffRightEdge_ReturnsFalse()
    {
        var state = OnScreen(left: 999_999, top: 200);
        Assert.IsFalse(WindowManager.IsOnScreen(state));
    }

    [TestMethod]
    public void IsOnScreen_WindowFarAboveTopEdge_ReturnsFalse()
    {
        var state = OnScreen(left: 200, top: -5000);
        Assert.IsFalse(WindowManager.IsOnScreen(state));
    }

    [TestMethod]
    public void IsOnScreen_WindowFarBelowBottomEdge_ReturnsFalse()
    {
        var state = OnScreen(left: 200, top: 999_999);
        Assert.IsFalse(WindowManager.IsOnScreen(state));
    }

    [TestMethod]
    public void IsOnScreen_TooNarrow_ReturnsFalse()
    {
        var state = OnScreen(left: 200, top: 200, width: 50, height: 800);
        Assert.IsFalse(WindowManager.IsOnScreen(state));
    }

    [TestMethod]
    public void IsOnScreen_TooShort_ReturnsFalse()
    {
        var state = OnScreen(left: 200, top: 200, width: 1200, height: 50);
        Assert.IsFalse(WindowManager.IsOnScreen(state));
    }

    // ── ResolveGeometry ───────────────────────────────────────────────────────

    [TestMethod]
    public void ResolveGeometry_NullGeometry_ReturnsDefaultState()
    {
        var result = WindowManager.ResolveGeometry(null, 0);

        Assert.AreEqual(100, result.Left);
        Assert.AreEqual(100, result.Top);
        Assert.AreEqual(1200, result.Width);
        Assert.AreEqual(800, result.Height);
        Assert.AreEqual("?f=/", result.Route);
    }

    [TestMethod]
    public void ResolveGeometry_OffScreenGeometry_FallsBackToDefaultWithoutLogger()
    {
        var offScreen = new SavedWindowState { Left = -50000, Top = -50000, Route = "?f=/x" };

        var result = WindowManager.ResolveGeometry(offScreen, 0);

        Assert.AreEqual(100, result.Left);
        Assert.AreEqual("?f=/x", result.Route, "the route survives, only the position resets");
    }

    [TestMethod]
    public void ResolveGeometry_OffScreenGeometry_WithLogger_FallsBackToDefault()
    {
        var offScreen = new SavedWindowState { Left = -50000, Top = -50000 };

        var result = WindowManager.ResolveGeometry(offScreen, 0, NullLogger.Instance);

        Assert.AreEqual(100, result.Left);
    }

    [TestMethod]
    public void ResolveGeometry_NullGeometry_WithOffset_AppliesOffset()
    {
        var result = WindowManager.ResolveGeometry(null, 48);

        Assert.AreEqual(148, result.Left);
        Assert.AreEqual(148, result.Top);
    }

    [TestMethod]
    public void ResolveGeometry_OnScreenGeometry_ReturnsOriginal()
    {
        var geometry = OnScreen(left: 200, top: 200, width: 1200, height: 800);

        var result = WindowManager.ResolveGeometry(geometry, 0);

        Assert.AreSame(geometry, result);
    }

    [TestMethod]
    public void ResolveGeometry_OffScreenGeometry_ReturnsDefaultWithRoutePreserved()
    {
        var geometry = new SavedWindowState
        {
            Left = -99999,
            Top = -99999,
            Width = 1200,
            Height = 800,
            Route = "?f=/photos"
        };

        var result = WindowManager.ResolveGeometry(geometry, 0);

        Assert.AreEqual("?f=/photos", result.Route);
        Assert.AreEqual(100, result.Left);
    }

    [TestMethod]
    public void ResolveGeometry_NullGeometry_RouteIsDefault()
    {
        var result = WindowManager.ResolveGeometry(null, 0);

        Assert.AreEqual("?f=/", result.Route);
    }
}
