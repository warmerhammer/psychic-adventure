using System.Windows;
using System.Windows.Controls;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser;

/// <summary>The Searches page; DataContext is a <see cref="SavedSearchesViewModel"/>.</summary>
public partial class SavedSearches : UserControl
{
    public SavedSearches()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    // Re-read on every visit (e.g. coming Back from a search adds to history).
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is SavedSearchesViewModel vm) await vm.RefreshAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"SavedSearches.xaml.cs > OnLoaded() :: {ex.Message}");
        }
    }
}
