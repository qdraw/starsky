using Starsky.Desktop.Resources;
using Starsky.Desktop.Mvvm;

namespace Starsky.Desktop.ViewModels;

public sealed class SplashViewModel : ViewModelBase
{
    private string _statusText = Strings.Get("Splash.Starting");

    public SplashViewModel()
    {
        DismissCommand = new RelayCommand(() => DismissRequested?.Invoke(this, EventArgs.Empty));
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    /// <summary>Hides (not closes) the splash; startup still closes it when done.</summary>
    public RelayCommand DismissCommand { get; }

    public event EventHandler? DismissRequested;
}
