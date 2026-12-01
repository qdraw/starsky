using Starsky.Desktop.Mvvm;

namespace Starsky.Desktop.ViewModels;

public sealed class AboutViewModel : ViewModelBase
{
    public AboutViewModel(string version)
    {
        VersionText = $"Version {version}";
        CloseCommand = new RelayCommand(RequestClose);
    }

    public string VersionText { get; }
    public RelayCommand CloseCommand { get; }
}
