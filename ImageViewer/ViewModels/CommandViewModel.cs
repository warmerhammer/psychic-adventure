using System.Windows.Input;

namespace ImageViewer.ViewModels;

public class CommandViewModel : ViewModelBase
{
    public CommandViewModel(string displayName, ICommand command)
    {
        DisplayName = displayName;
        Command = command ?? throw new ArgumentNullException(nameof(command));
    }

    public ICommand Command { get; private set; }
}