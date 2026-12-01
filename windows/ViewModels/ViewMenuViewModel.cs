using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

public sealed class ViewMenuViewModel : ObservableObject
{
    private const double ZoomStep = 1.25;
    private const double MinZoom = 0.25;
    private const double MaxZoom = 5.0;

    private readonly BrowserSession _session;
    private readonly IExternalLauncher _launcher;
    private bool _isFullScreen;

    public ViewMenuViewModel(BrowserSession session, IExternalLauncher launcher)
    {
        _session = session;
        _launcher = launcher;

        ActualSizeCommand = new RelayCommand(() => SetZoom(_ => 1.0));
        ZoomInCommand = new RelayCommand(() => SetZoom(z => Math.Min(z * ZoomStep, MaxZoom)));
        ZoomOutCommand = new RelayCommand(() => SetZoom(z => Math.Max(z / ZoomStep, MinZoom)));
        ToggleFullScreenCommand = new RelayCommand(() => IsFullScreen = !IsFullScreen);
        DevToolsCommand = new RelayCommand(() => _session.Surface?.OpenDevTools());
        OpenInBrowserCommand = new RelayCommand(OpenCurrentPageInBrowser);
    }

    /// <summary>The view applies window chrome (style, state) when this changes.</summary>
    public bool IsFullScreen
    {
        get => _isFullScreen;
        private set => SetProperty(ref _isFullScreen, value);
    }

    public RelayCommand ActualSizeCommand { get; }
    public RelayCommand ZoomInCommand { get; }
    public RelayCommand ZoomOutCommand { get; }
    public RelayCommand ToggleFullScreenCommand { get; }
    public RelayCommand DevToolsCommand { get; }
    public RelayCommand OpenInBrowserCommand { get; }

    private void SetZoom(Func<double, double> next)
    {
        if (_session.Surface is { } browser)
        {
            browser.ZoomFactor = next(browser.ZoomFactor);
        }
    }

    private void OpenCurrentPageInBrowser()
    {
        var url = _session.Surface?.CurrentUrl;
        if (!string.IsNullOrEmpty(url))
        {
            _launcher.Open(url);
        }
    }
}
