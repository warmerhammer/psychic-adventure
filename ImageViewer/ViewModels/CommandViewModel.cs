using System.Windows.Input;

namespace ImageViewer.ViewModels;

public class CommandViewModel : ViewModelBase
{
    public CommandViewModel(string displayName, ICommand command)
    {
        if (command == null)
            throw new ArgumentNullException("command");
        DisplayName = displayName;
        Command = command;
    }

    public ICommand Command { get; private set; }
}