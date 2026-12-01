using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeDialogService : IDialogService
{
    public List<string> Errors { get; } = [];
    public List<(string Title, string Message, MessageKind Kind)> Messages { get; } = [];
    public int AboutCount;
    public int SettingsCount;
    public int UpdateCount;

    public void ShowError(string message) => Errors.Add(message);
    public void ShowMessage(string title, string message, MessageKind kind = MessageKind.Information) =>
        Messages.Add((title, message, kind));
    public void ShowAbout() => AboutCount++;
    public void ShowSettings() => SettingsCount++;
    public void ShowUpdate() => UpdateCount++;
}
