using Starsky.Desktop.Resources;
using Starsky.Desktop.Mvvm;

namespace Starsky.Desktop.ViewModels;

public sealed class AboutViewModel : ViewModelBase
{
    public AboutViewModel(string version)
    {
        VersionText = Strings.Format("About.Version", version);
        CloseCommand = new RelayCommand(RequestClose);
    }

    public string VersionText { get; }
    public RelayCommand CloseCommand { get; }
}
