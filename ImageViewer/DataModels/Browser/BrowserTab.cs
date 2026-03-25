using ImageViewer.ViewModels.Workspaces;

namespace ImageViewer.DataModels.Browser;

public class BrowserTab
{
    public int SelectedWorkspaceIndex { get; set; }
    public List<WorkspaceViewModel> BrowserWorkspaces { get; } = [];
}