using Microsoft.Extensions.Logging;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

/// <summary>
/// Builds a main window's view models. They share one <see cref="BrowserSession"/> per window,
/// which a container lifetime cannot express without a scope per window, so they are composed here.
/// </summary>
public class MainWindowViewModelFactory(
    ISettingsService settings,
    IFileEditService fileEdit,
    IUpdateService updateService,
    IDialogService dialogs,
    IExternalLauncher launcher,
    IMountWatcherLifecycle mountWatcher,
    ILoggerFactory loggers)
{
    public MainWindowViewModel Create(MainWindowInit init, IWindowManager windowManager)
    {
        var session = new BrowserSession(init.BaseUrl);

        var menu = new MainMenuViewModel(
            new FileMenuViewModel(session, settings, windowManager, fileEdit, dialogs,
                loggers.CreateLogger<FileMenuViewModel>()),
            new EditMenuViewModel(session),
            new SettingsMenuViewModel(session, dialogs, new MountWatcherMenuViewModel(mountWatcher, dialogs)),
            new ViewMenuViewModel(session, launcher),
            new HelpMenuViewModel(updateService, dialogs, launcher));

        return new MainWindowViewModel(init, session, menu, windowManager, dialogs, launcher,
            loggers.CreateLogger<MainWindowViewModel>());
    }
}
