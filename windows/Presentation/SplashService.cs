using System.Diagnostics.CodeAnalysis;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;
using Starsky.Desktop.Windows;

namespace Starsky.Desktop.Presentation;

[ExcludeFromCodeCoverage]
public class SplashService : ISplashService
{
    private SplashWindow? _window;

    public IProgress<string> Show()
    {
        var viewModel = new SplashViewModel();
        _window = new SplashWindow(viewModel);
        _window.Show();

        // Progress<T> posts to the context it was created on (the UI thread), so startup code
        // may report from anywhere without touching the dispatcher.
        return new Progress<string>(status => viewModel.StatusText = status);
    }

    public void Close()
    {
        _window?.Close();
        _window = null;
    }
}
