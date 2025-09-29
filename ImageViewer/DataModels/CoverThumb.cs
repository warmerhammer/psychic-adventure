using System.Windows.Media;

namespace ImageViewer.DataModels;

public class CoverThumb
{
    public string Path { get; set; }
    public ImageSource Thumbnail { get; set; }
}