using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AppLauncher.App;

/// <summary>Shown instead of the main window when the launcher cannot start (for example a broken catalog).</summary>
public sealed class StartupErrorWindow : Window
{
    public StartupErrorWindow(string message)
    {
        Title = "App Launcher";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = new StackPanel
        {
            Margin = new Thickness(28),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "App Launcher could not start", FontSize = 20, FontWeight = FontWeight.Bold },
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new TextBlock
                {
                    Text = "Fix the catalog (settings folder: %LOCALAPPDATA%\\AppLauncher) and start the launcher again.",
                    Opacity = 0.7,
                    TextWrapping = TextWrapping.Wrap,
                },
                new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right, Command = new CloseCommand(this) },
            },
        };
    }

    private sealed class CloseCommand(Window window) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => window.Close();
    }
}
