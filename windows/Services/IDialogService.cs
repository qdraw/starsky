namespace Starsky.Desktop.Services;

public enum MessageKind { Information, Warning, Error }

/// <summary>Everything that opens a window or message box on behalf of view models and services.</summary>
public interface IDialogService
{
    /// <summary>Modal error window.</summary>
    void ShowError(string message);

    /// <summary>Simple message box.</summary>
    void ShowMessage(string title, string message, MessageKind kind = MessageKind.Information);

    void ShowAbout();
    void ShowSettings();
    void ShowUpdate();
}
