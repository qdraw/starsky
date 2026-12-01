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
    private static ServiceProvider BuildProvider() => TestServiceProvider.Build();

    [TestMethod]
    public void Container_BuildsWithValidation()
    {
        using var provider = BuildProvider();
        Assert.IsNotNull(provider);
    }

    [TestMethod]
    [DataRow(typeof(IWindowManager))]
    [DataRow(typeof(ILanguageService))]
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
    public async Task MainWindowViewModel_IsBuiltByFactory_WithMenusSharingTheBrowser()
    {
        using var provider = BuildProvider();
        var init = new MainWindowInit("http://localhost:5000", "?f=/x", new SavedWindowState());

        var viewModel = provider.GetRequiredService<MainWindowViewModelFactory>()
            .Create(init, provider.GetRequiredService<IWindowManager>());
        var browser = new starsky.Tests.FakeCreateAn.FakeBrowserSurface();
        viewModel.AttachBrowser(browser);

        Assert.AreEqual("http://localhost:5000", viewModel.BaseUrl);
        Assert.AreEqual("?f=/x", viewModel.CurrentRoute);
        // A menu command reaching the browser attached to the window proves they share one session.
        await viewModel.Menu.Edit.EditActionCommand.ExecuteAsync("copy");
        Assert.AreEqual("document.execCommand('copy')", browser.Scripts.Single());
    }
}
