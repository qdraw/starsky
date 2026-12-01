using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;
using Starsky.Desktop.Windows;

namespace Starsky.Desktop.Presentation;

/// <summary>
/// Builds a main window from the container plus the per-window <see cref="MainWindowInit"/>.
/// The provider is injected (not the window manager) so there is no construction cycle:
/// the manager needs the factory, and the new view model needs the manager.
/// </summary>
[ExcludeFromCodeCoverage]
public class MainWindowFactory(IServiceProvider provider) : IMainWindowFactory
{
    public IMainWindow Create(MainWindowInit init)
    {
        var viewModel = ActivatorUtilities.CreateInstance<MainWindowViewModel>(provider, init);
        return ActivatorUtilities.CreateInstance<MainWindow>(provider, viewModel);
    }
}
