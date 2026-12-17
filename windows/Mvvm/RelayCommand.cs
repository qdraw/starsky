using System.Windows.Input;

namespace Starsky.Desktop.Mvvm;

/// <summary>Synchronous <see cref="ICommand"/> that forwards to delegates.</summary>
public sealed class RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null) : ICommand
{
	public RelayCommand(Action execute, Func<bool>? canExecute = null)
		: this(_ => execute(), canExecute == null ? null : _ => canExecute())
	{
	}

	public event EventHandler? CanExecuteChanged;

	public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

	public void Execute(object? parameter) => execute(parameter);

	/// <summary>Call after the state that <c>canExecute</c> depends on changed.</summary>
	public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
