using Avalonia;
using Avalonia.Media;

namespace AppLauncher.App;

internal static class Program
{
    private const string InstanceName = "AppLauncher.SingleInstance";

    [STAThread]
    public static int Main(string[] args)
    {
        // One launcher is enough: a second start would only fight the first one over Docker.
        using var instance = new SingleInstance(InstanceName);
        if (!instance.IsFirst)
        {
            instance.SignalExisting();
            return 0;
        }

        App.Instance = instance;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
            .LogToTrace();
}
