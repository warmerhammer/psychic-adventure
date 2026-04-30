using ImageViewer_AVN.ViewModels.Workspaces;

namespace ImageViewer_AVN.DataModels.Browser;

public class BrowserTab
{
    public int SelectedWorkspaceIndex { get; set; }
    public List<WorkspaceViewModel> BrowserWorkspaces { get; } = [];
}