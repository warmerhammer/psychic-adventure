using System.Diagnostics;
using System.Windows.Input;

namespace ImageViewer_AVN.Commands;

public class RelayCommand(Action<object?> execute, Predicate<object>? canExecute = null)
    : ICommand
{
    #region Fields

    private readonly Action<object> _execute = execute ?? throw new ArgumentNullException(nameof(execute));

    #endregion // Fields 

    #region ICommand Members

    [DebuggerStepThrough]
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter ?? new object()) ?? true;

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public void Execute(object? parameter)
    {
        _execute(parameter ?? new object());
    }

    #endregion // ICommand Members 
}