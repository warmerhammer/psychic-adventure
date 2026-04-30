using System.Windows;
using System.Windows.Controls;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

public class SavePageCardTemplateSelector : DataTemplateSelector
{
    public DataTemplate? SavePageTemplate { get; set; }
    public DataTemplate? SavedPageTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object? item, DependencyObject container)
    {
        return item is HomePageViewModel.AddNewPageMarker ? SavePageTemplate : SavedPageTemplate;
    }
}