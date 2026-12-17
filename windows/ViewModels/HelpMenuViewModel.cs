using Starsky.Desktop.Resources;
using System.Diagnostics.CodeAnalysis;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

public sealed class HelpMenuViewModel : ObservableObject
{
    [SuppressMessage("Style", "S1075:URIs should not be hardcoded", Justification = "used")]
    internal const string DocsUrl = "https://docs.qdraw.nl/";

    [SuppressMessage("Style", "S1075:URIs should not be hardcoded", Justification = "used")]
    internal const string ReleasesUrl = "https://github.com/qdraw/starsky/releases";

    private readonly IUpdateService _updateService;
    private readonly IDialogService _dialogs;

    public HelpMenuViewModel(IUpdateService updateService, IDialogService dialogs, IExternalLauncher launcher)
    {
        _updateService = updateService;
        _dialogs = dialogs;

        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync);
        DocumentationCommand = new RelayCommand(() => launcher.Open(DocsUrl));
        ReleaseOverviewCommand = new RelayCommand(() => launcher.Open(ReleasesUrl));
        AboutCommand = new RelayCommand(dialogs.ShowAbout);
    }

    /// <summary>The updater only works for installed (Velopack) builds, so the menu items hide otherwise.</summary>
    public bool IsUpdateMenuVisible => _updateService.IsVelopackAvailable;

    public AsyncRelayCommand CheckForUpdatesCommand { get; }
    public RelayCommand DocumentationCommand { get; }
    public RelayCommand ReleaseOverviewCommand { get; }
    public RelayCommand AboutCommand { get; }

    private async Task CheckForUpdatesAsync()
    {
        if (await _updateService.CheckNowAsync())
        {
            _dialogs.ShowUpdate();
        }
        else
        {
            _dialogs.ShowMessage(Strings.Get("Help.UpdateCheckTitle"), Strings.Get("Help.UpToDate"));
        }
    }
}
