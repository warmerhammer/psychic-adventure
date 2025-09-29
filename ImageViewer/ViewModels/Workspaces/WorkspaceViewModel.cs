using System.Windows.Input;
using ImageViewer.Repos;

namespace ImageViewer.ViewModels;

public class WorkspaceViewModel : ViewModelBase
{
    public ICommand CloseCommand { get; }
    public event EventHandler RequestClose;

    public WorkspaceViewModel()
    {
    }

    private void OnRequestClose(object? sender, EventArgs e)
    {
    }
}