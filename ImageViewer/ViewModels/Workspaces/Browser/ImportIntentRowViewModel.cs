using System.Windows.Input;
using ImageViewer.Data.Enums;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class ImportIntentRowViewModel
{
    private Guid IntentId;

    private Guid ComicId;

    private string SourceUrlHost; //display-only

    private ImportStatus Status;

    private string StatusText;

    private double? Progress;

    private ICommand OpenReader; // when imported

    private ICommand Dismiss;
}