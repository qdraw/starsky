namespace Starsky.Desktop.ViewModels;

/// <summary>
/// Per-window state shared by the main window's view models: the origin the window is bound to
/// and the browser the view provides once it is ready.
/// </summary>
public sealed class BrowserSession(string baseUrl)
{
    public string BaseUrl { get; } = baseUrl;

    public IBrowserSurface? Surface { get; set; }

    /// <summary>Sends a keydown to the web app, which owns shortcuts such as Ctrl+E.</summary>
    public async Task DispatchKeyAsync(string key, bool ctrl = false, bool shift = false)
    {
        if (Surface == null)
        {
            return;
        }

        await Surface.ExecuteScriptAsync(
            $"document.dispatchEvent(new KeyboardEvent('keydown', {{ key: '{key}', ctrlKey: {ToJs(ctrl)}, shiftKey: {ToJs(shift)}, bubbles: true }}))");
    }

    private static string ToJs(bool value) => value ? "true" : "false";
}
