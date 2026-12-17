using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace starsky.Tests.Helpers;

/// <summary>
/// One long-lived STA thread with a dispatcher and the app's shared resources, so tests can
/// construct real windows without showing them. Binding errors are collected.
/// </summary>
internal static class WpfTestHost
{
    private sealed class BindingErrorListener : TraceListener
    {
        public List<string> Errors { get; } = [];
        public override void Write(string? message) { }
        public override void WriteLine(string? message)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                lock (Errors)
                {
                    Errors.Add(message);
                }
            }
        }
    }

    private static readonly BindingErrorListener Listener = new();
    private static readonly Lazy<Dispatcher> UiDispatcher = new(Start);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();

        var thread = new Thread(() =>
        {
            // Not Starsky.Desktop.App: its OnStartup would start the real backend. The shared
            // resource dictionaries are all the windows need from the application.
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Starsky.Desktop;component/Resources/Converters.xaml")
            });

            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(Listener);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "WpfTestHost" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }

    public static T Run<T>(Func<T> action) => UiDispatcher.Value.Invoke(action);

    public static void Run(Action action) => UiDispatcher.Value.Invoke(action);

    /// <summary>
    /// Lets WPF finish deferred work (bindings activate at DataBind priority, after construction).
    /// Call from inside <see cref="Run{T}"/> before reading bound values.
    /// </summary>
    public static void PumpPending()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Binding errors raised since the last call.</summary>
    public static string[] TakeBindingErrors()
    {
        // Binding traces are written as the dispatcher processes bindings; flush pending work first.
        UiDispatcher.Value.Invoke(() => { }, DispatcherPriority.ContextIdle);
        lock (Listener.Errors)
        {
            var errors = Listener.Errors.ToArray();
            Listener.Errors.Clear();
            return errors;
        }
    }

    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
