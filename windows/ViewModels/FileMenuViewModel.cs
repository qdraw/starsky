using Starsky.Desktop.Resources;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Models;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

public sealed class FileMenuViewModel : ObservableObject
{
    private readonly BrowserSession _session;
    private readonly ISettingsService _settings;
    private readonly IFileEditService _fileEdit;
    private readonly IDialogService _dialogs;
    private readonly ILogger<FileMenuViewModel> _logger;

    public FileMenuViewModel(
        BrowserSession session,
        ISettingsService settings,
        IWindowManager windowManager,
        IFileEditService fileEdit,
        IDialogService dialogs,
        ILogger<FileMenuViewModel> logger)
    {
        _session = session;
        _settings = settings;
        _fileEdit = fileEdit;
        _dialogs = dialogs;
        _logger = logger;

        NewWindowCommand = new RelayCommand(() => windowManager.OpenMainWindow(null, null));
        ReloadAllCommand = new RelayCommand(windowManager.ReloadAll);
        EditFileCommand = new AsyncRelayCommand(EditFileAsync);
    }

    public RelayCommand NewWindowCommand { get; }
    public RelayCommand ReloadAllCommand { get; }
    public AsyncRelayCommand EditFileCommand { get; }

    private async Task EditFileAsync()
    {
        var browser = _session.Surface;
        if (browser == null)
        {
            return;
        }

        if (_settings.Current.Mode == RuntimeMode.Local)
        {
            // The web app owns the "edit in editor" flow locally; forward the shortcut to it.
            await _session.DispatchKeyAsync("e", ctrl: true);
            return;
        }

        var currentUrl = browser.CurrentUrl;
        if (currentUrl == null)
        {
            return;
        }

        try
        {
            var cookieHeader = await browser.GetCookieHeaderAsync(_session.BaseUrl);
            var result = await _fileEdit.OpenAsync(currentUrl, _session.BaseUrl, cookieHeader);
            if (!result.Success)
            {
                _dialogs.ShowError(result.Error!);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EditFile failed");
            _dialogs.ShowError(Strings.Format("Error.OpenFile", ex.Message));
        }
    }
}
