using Starsky.Desktop.Mvvm;

namespace Starsky.Desktop.ViewModels;

public sealed class ErrorViewModel : ViewModelBase
{
    public ErrorViewModel(string message)
    {
        Message = message;
        CloseCommand = new RelayCommand(RequestClose);
    }

    public string Message { get; }
    public RelayCommand CloseCommand { get; }
}
