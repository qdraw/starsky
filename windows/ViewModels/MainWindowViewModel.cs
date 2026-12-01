using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Models;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

/// <summary>
/// Behaviour of one main window: menu commands, navigation rules and route tracking.
/// The window forwards browser events here and supplies the browser through
/// <see cref="AttachBrowser"/>.
/// </summary>
[SuppressMessage("Sonar", "S107: Methods should not have too many parameters",
    Justification = "Constructor injection of collaborators")]
public sealed class MainWindowViewModel : ViewModelBase
{
    [SuppressMessage("Style", "S1075:URIs should not be hardcoded", Justification = "used")]
    internal const string DocsUrl = "https://docs.qdraw.nl/";

    [SuppressMessage("Style", "S1075:URIs should not be hardcoded", Justification = "used")]
    internal const string ReleasesUrl = "https://github.com/qdraw/starsky/releases";

    private const double ZoomStep = 1.25;
    private const double MinZoom = 0.25;
    private const double MaxZoom = 5.0;

    private readonly MainWindowInit _init;
    private readonly ISettingsService _settings;
    private readonly IWindowManager _windowManager;
    private readonly IFileEditService _fileEdit;
    private readonly IUpdateService _updateService;
    private readonly IDialogService _dialogs;
    private readonly IExternalLauncher _launcher;
    private readonly ILogger<MainWindowViewModel> _logger;

    private IBrowserSurface? _browser;
    private bool _isFullScreen;

    public MainWindowViewModel(
        MainWindowInit init,
        ISettingsService settings,
        IWindowManager windowManager,
        IFileEditService fileEdit,
        IUpdateService updateService,
        IDialogService dialogs,
        IExternalLauncher launcher,
        MountWatcherMenuViewModel mountWatcher,
        ILogger<MainWindowViewModel> logger)
    {
        _init = init;
        _settings = settings;
        _windowManager = windowManager;
        _fileEdit = fileEdit;
        _updateService = updateService;
        _dialogs = dialogs;
        _launcher = launcher;
        _logger = logger;
        MountWatcher = mountWatcher;
        CurrentRoute = init.InitialRoute;

        NewWindowCommand = new RelayCommand(() => _windowManager.OpenMainWindow(null, null));
        ReloadAllCommand = new RelayCommand(_windowManager.ReloadAll);
        EditFileCommand = new AsyncRelayCommand(EditFileAsync);
        ConnectionSettingsCommand = new RelayCommand(_dialogs.ShowSettings);
        AppSettingsCommand = new AsyncRelayCommand(() => DispatchKeyAsync("k", ctrl: true, shift: true));
        EditActionCommand = new AsyncRelayCommand(p => ExecEditCommandAsync((string)p!));
        ActualSizeCommand = new RelayCommand(() => SetZoom(_ => 1.0));
        ZoomInCommand = new RelayCommand(() => SetZoom(z => Math.Min(z * ZoomStep, MaxZoom)));
        ZoomOutCommand = new RelayCommand(() => SetZoom(z => Math.Max(z / ZoomStep, MinZoom)));
        ToggleFullScreenCommand = new RelayCommand(() => IsFullScreen = !IsFullScreen);
        DevToolsCommand = new RelayCommand(() => _browser?.OpenDevTools());
        OpenInBrowserCommand = new RelayCommand(OpenCurrentPageInBrowser);
        DocumentationCommand = new RelayCommand(() => _launcher.Open(DocsUrl));
        ReleaseOverviewCommand = new RelayCommand(() => _launcher.Open(ReleasesUrl));
        AboutCommand = new RelayCommand(_dialogs.ShowAbout);
        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync);
        CloseWindowCommand = new RelayCommand(RequestClose);
    }

    public MountWatcherMenuViewModel MountWatcher { get; }

    public string BaseUrl => _init.BaseUrl;
    public SavedWindowState InitialGeometry => _init.Geometry;

    /// <summary>Path + query + fragment of the page currently shown; persisted so windows can be restored.</summary>
    public string CurrentRoute { get; private set; }

    /// <summary>The updater only works for installed (Velopack) builds, so the menu items hide otherwise.</summary>
    public bool IsUpdateMenuVisible => _updateService.IsVelopackAvailable;

    public bool IsFullScreen
    {
        get => _isFullScreen;
        private set => SetProperty(ref _isFullScreen, value);
    }

    public RelayCommand NewWindowCommand { get; }
    public RelayCommand ReloadAllCommand { get; }
    public AsyncRelayCommand EditFileCommand { get; }
    public RelayCommand ConnectionSettingsCommand { get; }
    public AsyncRelayCommand AppSettingsCommand { get; }

    /// <summary>Runs <c>document.execCommand</c> with the command name given as parameter (undo, copy, …).</summary>
    public AsyncRelayCommand EditActionCommand { get; }

    public RelayCommand ActualSizeCommand { get; }
    public RelayCommand ZoomInCommand { get; }
    public RelayCommand ZoomOutCommand { get; }
    public RelayCommand ToggleFullScreenCommand { get; }
    public RelayCommand DevToolsCommand { get; }
    public RelayCommand OpenInBrowserCommand { get; }
    public RelayCommand DocumentationCommand { get; }
    public RelayCommand ReleaseOverviewCommand { get; }
    public RelayCommand AboutCommand { get; }
    public AsyncRelayCommand CheckForUpdatesCommand { get; }
    public RelayCommand CloseWindowCommand { get; }

    public void AttachBrowser(IBrowserSurface browser) => _browser = browser;

    /// <summary>Called by the view once the browser engine is initialised.</summary>
    public void OnBrowserReady()
    {
        var startUrl = NavigationService.BuildStartUrl(_init.BaseUrl, CurrentRoute);
        _logger.LogInformation("Navigating main window to {Url}", startUrl);
        _browser?.Navigate(startUrl);
    }

    public void OnBrowserInitializationFailed(Exception ex)
    {
        _logger.LogError(ex, "WebView2 initialization failed");
        _dialogs.ShowError($"Failed to initialize WebView2:\n{ex.Message}");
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

    private async Task EditFileAsync()
    {
        if (_browser == null)
        {
            return;
        }

        if (_settings.Current.Mode == RuntimeMode.Local)
        {
            // The web app owns the "edit in editor" flow locally; forward the shortcut to it.
            await DispatchKeyAsync("e", ctrl: true);
            return;
        }

        var currentUrl = _browser.CurrentUrl;
        if (currentUrl == null)
        {
            return;
        }

        try
        {
            var cookieHeader = await _browser.GetCookieHeaderAsync(_init.BaseUrl);
            var result = await _fileEdit.OpenAsync(currentUrl, _init.BaseUrl, cookieHeader);
            if (!result.Success)
            {
                _dialogs.ShowError(result.Error!);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EditFile failed");
            _dialogs.ShowError($"Failed to open file:\n{ex.Message}");
        }
    }

    private async Task DispatchKeyAsync(string key, bool ctrl = false, bool shift = false)
    {
        if (_browser == null)
        {
            return;
        }

        await _browser.ExecuteScriptAsync(
            $"document.dispatchEvent(new KeyboardEvent('keydown', {{ key: '{key}', ctrlKey: {ToJs(ctrl)}, shiftKey: {ToJs(shift)}, bubbles: true }}))");
    }

    private static string ToJs(bool value) => value ? "true" : "false";

    private async Task ExecEditCommandAsync(string command)
    {
        if (_browser != null)
        {
            await _browser.ExecuteScriptAsync($"document.execCommand('{command}')");
        }
    }

    private void SetZoom(Func<double, double> next)
    {
        if (_browser != null)
        {
            _browser.ZoomFactor = next(_browser.ZoomFactor);
        }
    }

    private void OpenCurrentPageInBrowser()
    {
        var url = _browser?.CurrentUrl;
        if (!string.IsNullOrEmpty(url))
        {
            _launcher.Open(url);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (await _updateService.CheckNowAsync())
        {
            _dialogs.ShowUpdate();
        }
        else
        {
            _dialogs.ShowMessage("Check for Updates", "You are running the latest version.");
        }
    }
}
