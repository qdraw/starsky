using Microsoft.Extensions.DependencyInjection;
using Starsky.Desktop.Models;

namespace Starsky.Desktop.ViewModels;

/// <summary>
/// Builds a main window's view models. They share one <see cref="BrowserSession"/> per window,
/// which a container lifetime cannot express without a scope per window, so it is passed explicitly.
/// </summary>
public class MainWindowViewModelFactory(IServiceProvider provider)
{
    public MainWindowViewModel Create(MainWindowInit init)
    {
        var session = new BrowserSession(init.BaseUrl);

        var menu = new MainMenuViewModel(
            ActivatorUtilities.CreateInstance<FileMenuViewModel>(provider, session),
            ActivatorUtilities.CreateInstance<EditMenuViewModel>(provider, session),
            ActivatorUtilities.CreateInstance<SettingsMenuViewModel>(provider, session),
            ActivatorUtilities.CreateInstance<ViewMenuViewModel>(provider, session),
            ActivatorUtilities.CreateInstance<HelpMenuViewModel>(provider));

        return ActivatorUtilities.CreateInstance<MainWindowViewModel>(provider, init, session, menu);
    }
}
