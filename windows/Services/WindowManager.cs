using System.Windows;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

/// <summary>
/// Owns the lifetime of all main windows: opening, restoring, persisting and closing them.
/// Windows are created through <see cref="IMainWindowFactory"/>, so this class has no UI dependency
/// beyond screen metrics.
/// </summary>
public class WindowManager(
	IRoutePersistenceService routes,
	INavigationService navigation,
	IMainWindowFactory windowFactory,
	IApplicationController application,
	ILogger<WindowManager> logger) : IWindowManager
{
	private readonly List<IMainWindow> _mainWindows = [];
	private int? _localPort;

	public bool IsTerminating { get; private set; }

	// True when this is the only window left; closing it then exits the app, so its state is kept.
	internal bool IsLastOpenWindow => _mainWindows.Count == 1;

	public void SetLocalPort(int port) => _localPort = port;

	internal static SavedWindowState ResolveGeometry(
		SavedWindowState? geometry, int offset, ILogger? logger = null)
	{
		if (geometry != null && IsOnScreen(geometry))
		{
			return geometry;
		}

		if (geometry != null)
		{
			logger?.LogWarning("Saved window geometry is off-screen; resetting to default position");
		}

		return new SavedWindowState
		{
			Left = 100 + offset,
			Top = 100 + offset,
			Width = 1200,
			Height = 800,
			Route = geometry?.Route ?? "?f=/"
		};
	}

	public void OpenMainWindow(string? route, SavedWindowState? geometry)
	{
		var baseUrl = navigation.GetEffectiveBaseUrl(_localPort);
		var offset = _mainWindows.Count * 24;
		var state = ResolveGeometry(geometry, offset, logger);

		var window = windowFactory.Create(new MainWindowInit(baseUrl, route ?? "?f=/", state), this);

		_mainWindows.Add(window);
		window.Closing += (_, _) => OnWindowClosing(window);
		window.Closed += (_, _) => OnWindowClosed(window);

		window.Show();
	}

	private void OnWindowClosing(IMainWindow window)
	{
		// When terminating, CloseAll() already snapshotted all windows before Close() was called.
		if (IsTerminating)
		{
			return;
		}

		// Last window: closing exits the app, so keep its state for the next launch.
		// Otherwise leave it out so a window the user closed is not restored.
		PersistStates(IsLastOpenWindow ? null : window);
	}

	private void OnWindowClosed(IMainWindow window)
	{
		_mainWindows.Remove(window);
		if (_mainWindows.Count == 0 && !IsTerminating)
		{
			application.Shutdown();
		}
	}

	public void RestoreWindows()
	{
		var saved = routes.GetRoutes();
		if (saved.Count == 0)
		{
			OpenMainWindow(null, null);
			return;
		}

		foreach (var state in saved)
		{
			OpenMainWindow(state.Route, state);
		}
	}

	private void PersistStates(IMainWindow? exclude) =>
		routes.SaveAll(_mainWindows
			.Where(w => w != exclude)
			.Select(w => w.GetCurrentState())
			.ToList());

	public void PersistCurrentState() => PersistStates(null);

	public void CloseAll(bool saveState = true)
	{
		IsTerminating = true;
		// Skip when _mainWindows is already empty: the last window saved its own
		// state in OnWindowClosing before triggering Shutdown(), so overwriting
		// with an empty list here would discard it.
		if (saveState && _mainWindows.Count > 0)
		{
			PersistStates(null);
		}

		foreach (var w in _mainWindows.ToList())
		{
			try { w.Close(); } catch { /* best-effort */ }
		}

		_mainWindows.Clear();
	}

	public void ReopenAll()
	{
		CloseAll(saveState: false);
		routes.ClearAll();
		IsTerminating = false;
		OpenMainWindow(null, null);
	}

	public void ReloadAll()
	{
		foreach (var w in _mainWindows)
		{
			w.Reload();
		}
	}

	// Maximized windows are always valid — WPF snaps them to the nearest screen.
	// For normal windows, require that a usable strip of the title bar (≥100 px wide,
	// ≥1 px of height) intersects the virtual desktop so the user can grab and move it.
	internal static bool IsOnScreen(SavedWindowState state)
	{
		if (state.IsMaximized)
		{
			return true;
		}

		if (state.Width < 200 || state.Height < 100)
		{
			return false;
		}

		var vLeft = SystemParameters.VirtualScreenLeft;
		var vTop = SystemParameters.VirtualScreenTop;
		var vRight = vLeft + SystemParameters.VirtualScreenWidth;
		var vBottom = vTop + SystemParameters.VirtualScreenHeight;

		// Window right edge must be far enough right, and left edge far enough left,
		// that at least 100 px of the title bar is reachable.
		const double minTitleBarVisible = 100;
		return state.Left + state.Width > vLeft + minTitleBarVisible
		       && state.Left < vRight - minTitleBarVisible
		       && state.Top < vBottom
		       && state.Top + 30 > vTop;
	}
}
