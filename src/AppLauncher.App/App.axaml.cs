using AppLauncher.Core;
using AppLauncher.Core.Compose;
using AppLauncher.Core.Monitoring;
using AppLauncher.Core.Reconciler;
using AppLauncher.Docker;
using AppLauncher.Docker.Desktop;
using AppLauncher.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Reconciler = AppLauncher.Core.Reconciler.Reconciler;

namespace AppLauncher.App;

public sealed class App : Application, IDisposable
{
    private FileDiagnostics? _diagnostics;

    private readonly CancellationTokenSource _shutdown = new();
    private DockerEngine? _engine;
    private ReconcileGateway? _gateway;
    private MainViewModel? _viewModel;
    private MainWindow? _window;

    /// <summary>Set by Program: the single-instance guard, so a second start can ask this one to show its window.</summary>
    public static SingleInstance? Instance { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                StartLauncher(desktop);
            }
            catch (Exception ex)
            {
                desktop.MainWindow = new StartupErrorWindow(ex.Message);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void StartLauncher(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var settings = LauncherSettings.Load();
        _diagnostics = new FileDiagnostics(Path.Combine(LauncherSettings.Folder, "logs"));
        _diagnostics.LogInfo($"AppLauncher {AppInfo.Version} starting");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => _diagnostics.LogError($"unhandled exception: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => _diagnostics.LogError($"unobserved task exception: {e.Exception}");
        var catalog = settings.LoadCatalog();
        _diagnostics.LogInfo($"catalog loaded: {catalog.Apps.Count} apps, hub {catalog.Hub.Id}");

        var processes = new CliProcessRunner();
        _engine = new DockerEngine();
        var compose = new ComposeRunner(processes);
        var dockerDesktop = new DockerDesktopController(processes, _engine, new Win32DockerWindows());
        IMonitoringTargets? targets = catalog.Hub.TargetsPath is { } folder ? new FileMonitoringTargets(folder) : null;
        _gateway = new ReconcileGateway(catalog, new Reconciler(catalog, _engine, compose, dockerDesktop, targets));
        _viewModel = new MainViewModel(catalog, _engine, _gateway, new AvaloniaDispatcher(), shell: new SystemShell(), targets: targets, diagnostics: _diagnostics);

        _window = new MainWindow { DataContext = _viewModel };
        desktop.MainWindow = _window;
        if (desktop.Args?.Contains("--minimized") == true)
        {
            _window.ShowInTaskbar = false;
            _window.WindowState = WindowState.Minimized;
        }

        SetUpTray(desktop);
        Instance?.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(ShowWindow), _shutdown.Token);
        _ = _viewModel.RunAsync(_shutdown.Token);
    }

    private void SetUpTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var open = new NativeMenuItem("Open App Launcher");
        open.Click += (_, _) => ShowWindow();

        var allOff = new NativeMenuItem("Switch everything off");
        allOff.Click += (_, _) => _viewModel!.AllOffCommand.Execute(null);

        var logs = new NativeMenuItem("Open log folder");
        logs.Click += (_, _) => OpenLogFolder();

        var version = new NativeMenuItem($"Version {AppInfo.Version}") { IsEnabled = false };

        var quit = new NativeMenuItem("Quit (leaves Docker as it is)");
        quit.Click += (_, _) => Quit(desktop);

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AppLauncher/Assets/app-icon.png"))),
            ToolTipText = "App Launcher",
            Menu = [open, allOff, new NativeMenuItemSeparator(), logs, version, new NativeMenuItemSeparator(), quit],
            IsVisible = true,
        };
        tray.Clicked += (_, _) => ShowWindow();
        TrayIcon.SetIcons(this, [tray]);

        _viewModel!.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Summary))
            {
                tray.ToolTipText = $"App Launcher - {_viewModel.Summary}";
            }
        };
    }

    private void OpenLogFolder()
    {
        if (_diagnostics is { } diagnostics)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(diagnostics.Folder) { UseShellExecute = true });
        }
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.ShowInTaskbar = true;
        _window.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _shutdown.Cancel();
        if (_window is not null)
        {
            _window.AllowClose = true;
        }

        Dispose();
        desktop.Shutdown();
    }

    public void Dispose()
    {
        _diagnostics?.LogInfo("AppLauncher stopping");
        _shutdown.Dispose();
        _viewModel?.Dispose();
        _gateway?.Dispose();
        _engine?.Dispose();
    }
}
