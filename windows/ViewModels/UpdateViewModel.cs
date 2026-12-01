using Starsky.Desktop.Resources;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.ViewModels;

public sealed class UpdateViewModel : ViewModelBase
{
    private readonly IUpdateService _updateService;
    private readonly IExternalLauncher _launcher;
    private readonly IDialogService _dialogs;
    private bool _isBusy;

    public UpdateViewModel(IUpdateService updateService, IExternalLauncher launcher, IDialogService dialogs)
    {
        _updateService = updateService;
        _launcher = launcher;
        _dialogs = dialogs;

        ActionCommand = new AsyncRelayCommand(ApplyAsync);
        CloseCommand = new RelayCommand(Close);
    }

    public string ActionButtonText => _updateService.IsGitHubFallbackUpdate ? Strings.Get("Update.ActionRelease") : Strings.Get("Update.ActionInstall");

    public string Description => Strings.Get(_updateService.IsGitHubFallbackUpdate ? "Update.DescriptionRelease" : "Update.DescriptionInstall");

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    public bool IsIdle => !_isBusy;

    public AsyncRelayCommand ActionCommand { get; }
    public RelayCommand CloseCommand { get; }

    private async Task ApplyAsync()
    {
        if (_updateService.IsGitHubFallbackUpdate)
        {
            _updateService.RecordWarningShown();
            _launcher.Open(_updateService.PendingGitHubReleaseUrl!);
            RequestClose();
            return;
        }

        try
        {
            IsBusy = true;
            await _updateService.ApplyUpdateAsync();
        }
        catch (Exception ex)
        {
            IsBusy = false;
            _dialogs.ShowMessage(Strings.Get("Update.ErrorTitle"), Strings.Format("Update.Failed", ex.Message), MessageKind.Error);
        }
    }

    private void Close()
    {
        _updateService.RecordWarningShown();
        RequestClose();
    }
}
