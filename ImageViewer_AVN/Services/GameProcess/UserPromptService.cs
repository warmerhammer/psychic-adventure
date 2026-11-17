using System.Threading.Tasks;
using System.Windows;

namespace ImageViewer_AVN.Services.GameProcess;

/// <summary>
/// Lets services ask the user a yes/no question without depending on WPF directly.
/// </summary>
public interface IUserPromptService
{
    Task<bool> ConfirmAsync(string title, string message);
}

/// <summary>WPF implementation. Always shows the dialog on the UI thread.</summary>
public class WpfUserPromptService : IUserPromptService
{
    public Task<bool> ConfirmAsync(string title, string message) =>
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var owner = Application.Current.MainWindow;
            var result = owner is null
                ? System.Windows.MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question)
                : System.Windows.MessageBox.Show(owner, message, title, MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
            return result == MessageBoxResult.Yes;
        }).Task;
}