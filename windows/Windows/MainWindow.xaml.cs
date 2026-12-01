using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;

namespace Starsky.Desktop.Windows;

/// <summary>
/// View only: hosts WebView2, forwards its events to <see cref="MainWindowViewModel"/> and
/// applies window-chrome state (geometry, full screen) the view model cannot touch.
/// </summary>
[ExcludeFromCodeCoverage]
public partial class MainWindow : IMainWindow
{
    private readonly MainWindowViewModel _viewModel;
    private readonly IWebViewEnvironmentService _webViewEnv;
    private readonly WebView2BrowserSurface _browser;

    private EventHandler? _closingHandlers;
    private EventHandler? _closedHandlers;

    private WindowStyle _savedWindowStyle;
    private WindowState _savedWindowState;

    public MainWindow(MainWindowViewModel viewModel, IWebViewEnvironmentService webViewEnv)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _webViewEnv = webViewEnv;
        _browser = new WebView2BrowserSurface(WebView);
        DataContext = viewModel;

        var geometry = viewModel.InitialGeometry;
        Left = geometry.Left;
        Top = geometry.Top;
        Width = geometry.Width;
        Height = geometry.Height;
        if (geometry.IsMaximized)
        {
            WindowState = WindowState.Maximized;
        }

        viewModel.AttachBrowser(_browser);
        viewModel.CloseRequested += (_, _) => Close();
        viewModel.Menu.View.PropertyChanged += OnViewMenuPropertyChanged;

        Loaded += MainWindow_Loaded;
        Closing += (_, _) => _closingHandlers?.Invoke(this, EventArgs.Empty);
        Closed += (_, _) => _closedHandlers?.Invoke(this, EventArgs.Empty);
    }

    event EventHandler? IMainWindow.Closing
    {
        add => _closingHandlers += value;
        remove => _closingHandlers -= value;
    }

    event EventHandler? IMainWindow.Closed
    {
        add => _closedHandlers += value;
        remove => _closedHandlers -= value;
    }

    public void Reload() => Dispatcher.Invoke(_browser.Reload);

    public SavedWindowState GetCurrentState() => new()
    {
        Route = _viewModel.CurrentRoute,
        Left = Left,
        Top = Top,
        Width = ActualWidth,
        Height = ActualHeight,
        IsMaximized = WindowState == WindowState.Maximized
    };

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var env = await _webViewEnv.GetEnvironmentAsync();
            await WebView.EnsureCoreWebView2Async(env);

            var core = WebView.CoreWebView2;
            core.Settings.UserAgent = $"{core.Settings.UserAgent} starsky/{ApplicationInfo.Version}";

            core.NavigationStarting += (_, args) =>
            {
                if (!_viewModel.OnNavigationStarting(args.Uri))
                {
                    args.Cancel = true;
                }
            };
            core.SourceChanged += (_, _) => _viewModel.OnSourceChanged(core.Source);
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                _viewModel.OnNewWindowRequested(args.Uri);
            };

            _viewModel.OnBrowserReady();
        }
        catch (Exception ex)
        {
            _viewModel.OnBrowserInitializationFailed(ex);
        }
    }

    private void OnViewMenuPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewMenuViewModel.IsFullScreen))
        {
            ApplyFullScreen(_viewModel.Menu.View.IsFullScreen);
        }
    }

    private void ApplyFullScreen(bool fullScreen)
    {
        if (fullScreen)
        {
            _savedWindowStyle = WindowStyle;
            _savedWindowState = WindowState;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = _savedWindowStyle;
            WindowState = _savedWindowState;
        }
    }

    // SubmenuOpened has no command equivalent; refreshing here keeps the status current.
    private void MountWatcherMenu_SubmenuOpened(object sender, RoutedEventArgs e) =>
        _viewModel.Menu.Settings.MountWatcher.Refresh();
}
