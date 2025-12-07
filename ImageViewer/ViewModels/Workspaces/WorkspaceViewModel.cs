using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Repos;

namespace ImageViewer.ViewModels;

public class WorkspaceViewModel : ViewModelBase
{
    public ObservableCollection<CommandViewModel> Commands { get; } = [];
    public event EventHandler? RequestClose;
    private ICommand? _closeCommand;
    public ICommand CloseCommand => _closeCommand ??= new RelayCommand(_ => OnRequestClose(), _ => CanClose());
    protected virtual bool CanClose() => true;
    private void OnRequestClose() => RequestClose?.Invoke(this, EventArgs.Empty);


    protected WorkspaceViewModel()
    {
        Commands.Add(new CommandViewModel("CloseCommand", CloseCommand));
    }

    public virtual async void LoadContentAsync()
    {
    }
}