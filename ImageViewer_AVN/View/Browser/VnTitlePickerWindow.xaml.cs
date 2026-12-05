using System.Windows;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser;

/// <summary>The title picker as a modal window over the main window.</summary>
public partial class VnTitlePickerWindow : Window
{
    public VnTitlePickerWindow(VnTitlePickerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Close();
        Loaded += async (_, _) =>
        {
            SearchInput.Focus();
            SearchInput.CaretIndex = SearchInput.Text.Length;
            await viewModel.LoadAsync();
        };
    }
}

/// <summary><see cref="IVnTitlePicker"/> as <see cref="VnTitlePickerWindow"/>.</summary>
public sealed class WpfVnTitlePicker : IVnTitlePicker
{
    public TitleMatch? Pick(string heading, string initialQuery)
    {
        var viewModel = new VnTitlePickerViewModel(heading, initialQuery);
        var window = new VnTitlePickerWindow(viewModel);
        var owner = Application.Current?.MainWindow;
        if (owner is { IsVisible: true }) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.ShowDialog();
        return viewModel.Result;
    }
}
