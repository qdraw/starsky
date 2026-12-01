using System.Windows.Input;

namespace Starsky.Desktop.Mvvm;

/// <summary>
/// Async <see cref="ICommand"/>. It reports CanExecute = false while a run is in flight, which
/// disables the bound button/menu item and prevents re-entrancy without view code.
/// </summary>
public sealed class AsyncRelayCommand(Func<object?, Task> execute, Predicate<object?>? canExecute = null) : ICommand
{
	private bool _isRunning;

	public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
		: this(_ => execute(), canExecute == null ? null : _ => canExecute())
	{
	}

	public event EventHandler? CanExecuteChanged;

	public bool IsRunning => _isRunning;

	public bool CanExecute(object? parameter) => !_isRunning && (canExecute?.Invoke(parameter) ?? true);

	// ICommand.Execute is void; ExecuteAsync is the awaitable entry point (used by tests).
	public async void Execute(object? parameter) => await ExecuteAsync(parameter);

	public async Task ExecuteAsync(object? parameter = null)
	{
		if (!CanExecute(parameter))
		{
			return;
		}

		_isRunning = true;
		RaiseCanExecuteChanged();
		try
		{
			await execute(parameter);
		}
		finally
		{
			_isRunning = false;
			RaiseCanExecuteChanged();
		}
	}

	public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
