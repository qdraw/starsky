using Starsky.Desktop.Mvvm;

namespace Starsky.Desktop.ViewModels;

public sealed class EditMenuViewModel : ObservableObject
{
    private readonly BrowserSession _session;

    public EditMenuViewModel(BrowserSession session)
    {
        _session = session;
        EditActionCommand = new AsyncRelayCommand(p => ExecCommandAsync((string)p!));
    }

    /// <summary>Runs <c>document.execCommand</c> with the command name given as parameter (undo, copy, …).</summary>
    public AsyncRelayCommand EditActionCommand { get; }

    private async Task ExecCommandAsync(string command)
    {
        if (_session.Surface != null)
        {
            await _session.Surface.ExecuteScriptAsync($"document.execCommand('{command}')");
        }
    }
}
