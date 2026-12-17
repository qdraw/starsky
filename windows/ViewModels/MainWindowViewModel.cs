using Starsky.Desktop.Resources;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Models;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

/// <summary>
/// The window itself: what the embedded browser reports (navigation, route) and window closing.
/// Menu behaviour lives in <see cref="MainMenuViewModel"/>. The window forwards browser events here
/// and supplies the browser through <see cref="AttachBrowser"/>.
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly MainWindowInit _init;
    private readonly BrowserSession _session;
    private readonly IWindowManager _windowManager;
    private readonly IDialogService _dialogs;
    private readonly IExternalLauncher _launcher;
    private readonly ILogger<MainWindowViewModel> _logger;

    public MainWindowViewModel(
        MainWindowInit init,
        BrowserSession session,
        MainMenuViewModel menu,
        IWindowManager windowManager,
        IDialogService dialogs,
        IExternalLauncher launcher,
        ILogger<MainWindowViewModel> logger)
    {
        _init = init;
        _session = session;
        _windowManager = windowManager;
        _dialogs = dialogs;
        _launcher = launcher;
        _logger = logger;
        Menu = menu;
        CurrentRoute = init.InitialRoute;

        CloseWindowCommand = new RelayCommand(RequestClose);
    }

    public MainMenuViewModel Menu { get; }

    public string BaseUrl => _init.BaseUrl;
    public SavedWindowState InitialGeometry => _init.Geometry;

    /// <summary>Path + query + fragment of the page currently shown; persisted so windows can be restored.</summary>
    public string CurrentRoute { get; private set; }

    public RelayCommand CloseWindowCommand { get; }

    public void AttachBrowser(IBrowserSurface browser) => _session.Surface = browser;

    /// <summary>Called by the view once the browser engine is initialised.</summary>
    public void OnBrowserReady()
    {
        var startUrl = NavigationService.BuildStartUrl(_init.BaseUrl, CurrentRoute);
        _logger.LogInformation("Navigating main window to {Url}", startUrl);
        _session.Surface?.Navigate(startUrl);
    }

    public void OnBrowserInitializationFailed(Exception ex)
    {
        _logger.LogError(ex, "WebView2 initialization failed");
        _dialogs.ShowError(Strings.Format("Error.WebViewInit", ex.Message));
    }

    /// <returns>false when the navigation must be cancelled because it was handed to the system browser</returns>
    public bool OnNavigationStarting(string uriText)
    {
        if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri)
            || NavigationService.IsAllowedOrigin(uri, _init.BaseUrl))
        {
            return true;
        }

        _logger.LogInformation("Blocking navigation to {Uri}, opening in browser", uriText);
        _launcher.Open(uriText);
        return false;
    }

    public void OnSourceChanged(string source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri))
        {
            return;
        }

        CurrentRoute = uri.PathAndQuery + uri.Fragment;
        _windowManager.PersistCurrentState();
    }

    public void OnNewWindowRequested(string uriText)
    {
        if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri)
            || !NavigationService.IsAllowedOrigin(uri, _init.BaseUrl))
        {
            _launcher.Open(uriText);
            return;
        }

        _windowManager.OpenMainWindow(uri.PathAndQuery + uri.Fragment, null);
    }
}
