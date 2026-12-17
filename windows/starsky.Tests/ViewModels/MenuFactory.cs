using Microsoft.Extensions.Logging.Abstractions;
using starsky.Tests.FakeCreateAn;
using starsky.Tests.Helpers;
using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

/// <summary>Builds a full <see cref="MainMenuViewModel"/> from fakes for tests that only need it as a dependency.</summary>
internal static class MenuFactory
{
    public static MainMenuViewModel Create(
        BrowserSession session, FakeDialogService dialogs, FakeExternalLauncher launcher) =>
        new(
            new FileMenuViewModel(session, TestSettings.Create(), new FakeWindowManager(),
                new FakeFileEditService(), dialogs, NullLogger<FileMenuViewModel>.Instance),
            new EditMenuViewModel(session),
            new SettingsMenuViewModel(session, dialogs,
                new MountWatcherMenuViewModel(new FakeMountWatcherLifecycle(), dialogs)),
            new ViewMenuViewModel(session, launcher),
            new HelpMenuViewModel(new FakeUpdateService(), dialogs, launcher));
}
