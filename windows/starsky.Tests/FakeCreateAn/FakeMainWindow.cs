using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeMainWindow(MainWindowInit init) : IMainWindow
{
    public MainWindowInit Init { get; } = init;
    public bool IsShown;
    public int ReloadCount;
    public bool CloseThrows;

    public event EventHandler? Closing;
    public event EventHandler? Closed;

    public SavedWindowState GetCurrentState() => new()
    {
        Route = Init.InitialRoute,
        Left = Init.Geometry.Left,
        Top = Init.Geometry.Top,
        Width = Init.Geometry.Width,
        Height = Init.Geometry.Height
    };

    public void Reload() => ReloadCount++;
    public void Show() => IsShown = true;

    /// <summary>Mimics WPF: Close raises Closing, then Closed.</summary>
    public void Close()
    {
        if (CloseThrows)
        {
            throw new InvalidOperationException("close failed");
        }

        Closing?.Invoke(this, EventArgs.Empty);
        Closed?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class FakeMainWindowFactory : IMainWindowFactory
{
    public List<FakeMainWindow> Created { get; } = [];

    public IMainWindow Create(MainWindowInit init, IWindowManager windowManager)
    {
        var window = new FakeMainWindow(init);
        Created.Add(window);
        return window;
    }
}
