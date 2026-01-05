using ImageViewer.ViewModels;
using static System.String;

namespace ImageViewer.DataModels;

public class BrowserTab
{
    public int SelectedWorkspaceIndex { get; set; } = 0;
    public List<WorkspaceViewModel> BrowserWorkspaces { get; } = new List<WorkspaceViewModel>();
    public bool ShowCloseButton => true; // or logic for >1 tab
}