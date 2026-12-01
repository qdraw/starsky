using Microsoft.Extensions.DependencyInjection;
using starsky.Tests.Helpers;
using Starsky.Desktop.Composition;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.Composition;

/// <summary>
/// Guards the composition root: a missing registration or a dependency cycle otherwise only
/// shows up when the app starts.
/// </summary>
[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class CompositionRootTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStarskyDesktop();
        // Never read or write the real user settings from a test.
        services.AddSingleton<ISettingsService>(TestSettings.Create());
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [TestMethod]
    public void Container_BuildsWithValidation()
    {
        using var provider = BuildProvider();
        Assert.IsNotNull(provider);
    }

    [TestMethod]
    [DataRow(typeof(IWindowManager))]
    [DataRow(typeof(IApplicationLifecycle))]
    [DataRow(typeof(IDialogService))]
    [DataRow(typeof(ISplashService))]
    [DataRow(typeof(IMainWindowFactory))]
    [DataRow(typeof(IUpdateService))]
    [DataRow(typeof(IFileEditService))]
    [DataRow(typeof(IMountWatcherLifecycle))]
    [DataRow(typeof(UpdateCheckScheduler))]
    [DataRow(typeof(SettingsViewModel))]
    [DataRow(typeof(UpdateViewModel))]
    [DataRow(typeof(MountWatcherMenuViewModel))]
    public void Container_ResolvesRegisteredType(Type serviceType)
    {
        using var provider = BuildProvider();

        Assert.IsNotNull(provider.GetRequiredService(serviceType));
    }

    [TestMethod]
    public void Services_AreSingletons()
    {
        using var provider = BuildProvider();

        Assert.AreSame(provider.GetRequiredService<IWindowManager>(), provider.GetRequiredService<IWindowManager>());
        Assert.AreSame(
            provider.GetRequiredService<IFileWatcherService>(), provider.GetRequiredService<IFileWatcherService>());
    }

    [TestMethod]
    public void ViewModels_AreTransient()
    {
        using var provider = BuildProvider();

        Assert.AreNotSame(
            provider.GetRequiredService<SettingsViewModel>(), provider.GetRequiredService<SettingsViewModel>());
    }

    [TestMethod]
    public void MainWindowViewModel_IsBuiltFromContainerPlusPerWindowInit()
    {
        using var provider = BuildProvider();
        var init = new MainWindowInit("http://localhost:5000", "?f=/x", new SavedWindowState());

        // The same call MainWindowFactory makes.
        var viewModel = ActivatorUtilities.CreateInstance<MainWindowViewModel>(provider, init);

        Assert.AreEqual("http://localhost:5000", viewModel.BaseUrl);
        Assert.AreEqual("?f=/x", viewModel.CurrentRoute);
    }
}
