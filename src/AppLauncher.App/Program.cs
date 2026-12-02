using Avalonia;
using Avalonia.Media;

namespace AppLauncher.App;

internal static class Program
{
    private const string MutexName = @"Local\AppLauncher.SingleInstance";

    [STAThread]
    public static int Main(string[] args)
    {
        // One launcher is enough: a second start would only fight the first one over Docker.
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var isFirst);
        if (!isFirst)
        {
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
            .LogToTrace();
}
