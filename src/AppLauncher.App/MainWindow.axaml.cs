using Avalonia.Controls;
using Avalonia.Media;

namespace AppLauncher.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // With Mica or acrylic the pastel tint must show the material through the window; without
        // them (older Windows, remote sessions, tests) the solid fallback colour stays.
        ActualThemeVariantChanged += (_, _) => ApplyTransparency();
        Opened += (_, _) => ApplyTransparency();
    }

    /// <summary>Set by the app: closing the window hides it to the tray unless the user quits.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    private void ApplyTransparency()
    {
        if (ActualTransparencyLevel == WindowTransparencyLevel.Mica || ActualTransparencyLevel == WindowTransparencyLevel.AcrylicBlur)
        {
            Background = Brushes.Transparent;
        }
    }
}
