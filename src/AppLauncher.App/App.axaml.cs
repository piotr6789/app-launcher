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
    private readonly CancellationTokenSource _shutdown = new();
    private DockerEngine? _engine;
    private ReconcileGateway? _gateway;
    private MainViewModel? _viewModel;
    private MainWindow? _window;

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
        var catalog = settings.LoadCatalog();

        var processes = new CliProcessRunner();
        _engine = new DockerEngine();
        var compose = new ComposeRunner(processes);
        var dockerDesktop = new DockerDesktopController(processes, _engine, new Win32DockerWindows());
        IMonitoringTargets? targets = catalog.Hub.TargetsPath is { } folder ? new FileMonitoringTargets(folder) : null;
        _gateway = new ReconcileGateway(catalog, new Reconciler(catalog, _engine, compose, dockerDesktop, targets));
        _viewModel = new MainViewModel(catalog, _engine, _gateway, new AvaloniaDispatcher(), shell: new SystemShell(), targets: targets);

        _window = new MainWindow { DataContext = _viewModel };
        desktop.MainWindow = _window;
        if (desktop.Args?.Contains("--minimized") == true)
        {
            _window.ShowInTaskbar = false;
            _window.WindowState = WindowState.Minimized;
        }

        SetUpTray(desktop);
        _ = _viewModel.RunAsync(_shutdown.Token);
    }

    private void SetUpTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var open = new NativeMenuItem("Open App Launcher");
        open.Click += (_, _) => ShowWindow();

        var allOff = new NativeMenuItem("Switch everything off");
        allOff.Click += (_, _) => _viewModel!.AllOffCommand.Execute(null);

        var quit = new NativeMenuItem("Quit (leaves Docker as it is)");
        quit.Click += (_, _) => Quit(desktop);

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AppLauncher/Assets/app-icon.png"))),
            ToolTipText = "App Launcher",
            Menu = [open, allOff, new NativeMenuItemSeparator(), quit],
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
        _shutdown.Dispose();
        _viewModel?.Dispose();
        _gateway?.Dispose();
        _engine?.Dispose();
    }
}
