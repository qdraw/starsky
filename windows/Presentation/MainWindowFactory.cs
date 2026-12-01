using System.Diagnostics.CodeAnalysis;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;
using Starsky.Desktop.Windows;

namespace Starsky.Desktop.Presentation;

[ExcludeFromCodeCoverage]
public class MainWindowFactory(
    MainWindowViewModelFactory viewModels,
    IWebViewEnvironmentService webViewEnvironment) : IMainWindowFactory
{
    public IMainWindow Create(MainWindowInit init, IWindowManager windowManager) =>
        new MainWindow(viewModels.Create(init, windowManager), webViewEnvironment);
}
