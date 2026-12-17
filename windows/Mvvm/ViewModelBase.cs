namespace Starsky.Desktop.Mvvm;

/// <summary>
/// View model for a window. A view model cannot touch its window, so it asks the view to close
/// via <see cref="CloseRequested"/> and the window's code-behind subscribes.
/// </summary>
public abstract class ViewModelBase : ObservableObject
{
	public event EventHandler? CloseRequested;

	protected void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
