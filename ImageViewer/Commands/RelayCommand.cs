using System.Diagnostics;
using System.Windows.Input;

namespace ImageViewer.Commands;

public class RelayCommand : ICommand
{
    #region Fields

    private readonly Action<object> _execute;
    private readonly Predicate<object>? _canExecute;

    #endregion // Fields 

    #region Constructors

    public RelayCommand(Action<object?> execute, Predicate<object>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    #endregion // Constructors 

    #region ICommand Members

    [DebuggerStepThrough]
    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter ?? new object()) ?? true;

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