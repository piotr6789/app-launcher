using System.Collections.ObjectModel;
using System.Threading.Channels;
using AppLauncher.Core.Catalog;
using AppLauncher.Core.Docker;
using AppLauncher.Core.Monitoring;
using AppLauncher.Core.Reconciler;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AppLauncher.Presentation;

/// <summary>
/// The main window's brain. The cards' switches are the desired state; Docker is observed through
/// events and polling; every change is handed to the reconciler and its progress becomes the loader.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const int MaxNotices = 4;

    private readonly AppCatalog _catalog;
    private readonly IDockerEngine _engine;
    private readonly IReconcileGateway _gateway;
    private readonly IMonitoringTargets? _targets;
    private readonly IDiagnostics _log;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;
    private readonly MainViewModelOptions _options;
    private readonly Dictionary<string, AppCardViewModel> _byId;
    private readonly object _gate = new();

    private DesiredState _desired = DesiredState.AllOff;
    private ObservedState _observed = ObservedState.DockerDown;
    private bool _initialized;
    private int _pending;
    private TaskCompletionSource _idle = Completed();
    private DateTimeOffset _lastReconcileEnd = DateTimeOffset.MinValue;
    private DateTimeOffset _cooldownUntil = DateTimeOffset.MinValue;
    private DockerStatus? _transition;

    public MainViewModel(
        AppCatalog catalog,
        IDockerEngine engine,
        IReconcileGateway gateway,
        IUiDispatcher ui,
        TimeProvider? time = null,
        MainViewModelOptions? options = null,
        IShell? shell = null,
        IMonitoringTargets? targets = null,
        IDiagnostics? diagnostics = null)
    {
        _log = diagnostics ?? new NullDiagnostics();
        _targets = targets;
        _catalog = catalog;
        _engine = engine;
        _gateway = gateway;
        _ui = ui;
        _time = time ?? TimeProvider.System;
        _options = options ?? new MainViewModelOptions();

        Cards = [.. catalog.Apps.Select((a, i) => new AppCardViewModel(a, i, shell: shell))];
        Hub = new AppCardViewModel(catalog.Hub, catalog.Apps.Count, isHub: true, shell: shell);
        _byId = Cards.Append(Hub).ToDictionary(c => c.Id);

        foreach (var card in Cards)
        {
            card.UserChangedSwitches += OnUserChangedSwitches;
        }

        _gateway.Progress += OnProgress;
        Notices.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNotices));
    }

    public ObservableCollection<AppCardViewModel> Cards { get; }

    public AppCardViewModel Hub { get; }

    public ObservableCollection<NoticeViewModel> Notices { get; } = [];

    /// <summary>True until the first observation arrives; the view shows skeleton cards meanwhile.</summary>
    [ObservableProperty]
    private bool _isLoading = true;

    /// <summary>True while a reconcile run is in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProgressVisible))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DockerText), nameof(Summary), nameof(IsDockerOn), nameof(IsDockerTransition), nameof(HasNotices))]
    private DockerStatus _dockerStatus = DockerStatus.Unknown;

    [ObservableProperty]
    private string _progressText = string.Empty;

    /// <summary>0 to 1; the view animates the bar between values.</summary>
    [ObservableProperty]
    private double _progressValue;

    [ObservableProperty]
    private string _summary = "Looking at Docker\u2026";

    public bool IsProgressVisible => IsBusy;

    public bool IsDockerOn => DockerStatus == DockerStatus.On;

    public bool IsDockerTransition => DockerStatus is DockerStatus.Starting or DockerStatus.Stopping;

    public bool HasNotices => Notices.Count > 0;

    public string DockerText => DockerStatus switch
    {
        DockerStatus.On => "Docker on",
        DockerStatus.Off => "Docker off",
        DockerStatus.Starting => "Docker starting\u2026",
        DockerStatus.Stopping => "Docker stopping\u2026",
        _ => "Docker",
    };

    /// <summary>The latest observed state (useful for tray tooltips and tests).</summary>
    public ObservedState Observed => _observed;

    public void Dispose() => _gateway.Progress -= OnProgress;

    /// <summary>Completes when no reconcile started by this view model is running.</summary>
    public Task WaitForIdleAsync()
    {
        lock (_gate)
        {
            return _idle.Task;
        }
    }

    /// <summary>Reads Docker once and updates every card. On the first call the switches adopt what is running.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var available = await _engine.IsAvailableAsync(cancellationToken).ConfigureAwait(false);
        var containers = available
            ? await _engine.ListContainersAsync(null, cancellationToken).ConfigureAwait(false)
            : [];
        var observed = new ObservedState(available, containers, await ReadTargetsAsync(cancellationToken).ConfigureAwait(false));

        await _ui.InvokeAsync(() => ShowObserved(observed)).ConfigureAwait(false);
        await CorrectDriftAsync(observed).ConfigureAwait(false);
    }

    /// <summary>Observes Docker until cancelled: events when available, a poll as safety net.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var trigger = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        _ = Task.Run(() => WatchEventsAsync(trigger.Writer, cancellationToken), CancellationToken.None);
        _ = Task.Run(() => PollAsync(trigger.Writer, cancellationToken), CancellationToken.None);

        trigger.Writer.TryWrite(true);
        try
        {
            while (await trigger.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                await Task.Delay(_options.EventDebounce, cancellationToken).ConfigureAwait(false);
                trigger.Reader.TryRead(out _);
                try
                {
                    await RefreshAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Docker went away between two calls; the next trigger shows it as off.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    [RelayCommand]
    private Task AllOffAsync()
    {
        _desired = DesiredState.AllOff;
        foreach (var card in Cards)
        {
            card.SetSwitches(false, false);
        }

        return StartApplyAsync(auto: false);
    }

    private void OnUserChangedSwitches(object? sender, EventArgs e)
    {
        if (sender is not AppCardViewModel card || !_initialized)
        {
            return;
        }

        _desired = _desired.With(card.Id, new AppSwitches(card.IsRunning, card.IsMonitoring));
        _ = StartApplyAsync(auto: false);
    }

    private Task StartApplyAsync(bool auto)
    {
        lock (_gate)
        {
            if (_pending++ == 0)
            {
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        _ui.Post(() => IsBusy = true);
        return RunApplyAsync(auto);
    }

    private async Task RunApplyAsync(bool auto)
    {
        ReconcileResult? result = null;
        string? crash = null;
        try
        {
            result = await _gateway.ApplyAsync(_desired).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            crash = ex.Message;
            _log.LogError($"reconcile crashed: {ex}");
        }

        if (result is not null)
        {
            LogResult(result, auto);
        }

        var lastOne = false;
        lock (_gate)
        {
            lastOne = --_pending == 0;
        }

        _lastReconcileEnd = _time.GetUtcNow();
        var failed = crash is not null || result is { Succeeded: false };
        if (failed)
        {
            _cooldownUntil = _lastReconcileEnd + _options.DriftCooldown;
        }

        await _ui.InvokeAsync(() => ShowResult(result, crash)).ConfigureAwait(false);

        try
        {
            await RefreshAfterApplyAsync(failed && !auto && lastOne).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await _ui.InvokeAsync(() => Notify(NoticeKind.Error, $"Could not read Docker: {ex.Message}")).ConfigureAwait(false);
        }
        finally
        {
            if (lastOne)
            {
                await _ui.InvokeAsync(() =>
                {
                    IsBusy = false;
                    ProgressText = string.Empty;
                    ProgressValue = 0;
                    foreach (var card in _byId.Values)
                    {
                        card.BusyText = null;
                    }

                    _transition = null;
                }).ConfigureAwait(false);

                lock (_gate)
                {
                    _idle.TrySetResult();
                }
            }
        }
    }

    private async Task RefreshAfterApplyAsync(bool revertSwitches)
    {
        var available = await _engine.IsAvailableAsync().ConfigureAwait(false);
        var containers = available ? await _engine.ListContainersAsync().ConfigureAwait(false) : [];
        var observed = new ObservedState(available, containers, await ReadTargetsAsync().ConfigureAwait(false));

        await _ui.InvokeAsync(() =>
        {
            _transition = null;
            ShowObserved(observed);
            if (revertSwitches)
            {
                // Show the truth instead of a switch that did not take effect.
                _desired = DesiredState.FromObserved(_catalog, observed);
                SyncSwitchesFromDesired();
            }
        }).ConfigureAwait(false);
    }

    /// <summary>The registered scrape targets, or null when they are not managed or cannot be read right now.</summary>
    private async Task<IReadOnlySet<string>?> ReadTargetsAsync(CancellationToken cancellationToken = default)
    {
        if (_targets is null)
        {
            return null;
        }

        try
        {
            return await _targets.ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            return null; // a locked or missing folder must not break observation
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task CorrectDriftAsync(ObservedState observed)
    {
        // Never fight the user over Docker itself: if they opened or closed Docker Desktop by hand,
        // that is their call. Only app and hub services are brought back in line, and only while Docker runs.
        if (!_options.AutoCorrectDrift || !_initialized || !observed.DockerAvailable)
        {
            return;
        }

        var now = _time.GetUtcNow();
        bool idle;
        lock (_gate)
        {
            idle = _pending == 0;
        }

        if (!idle || now < _cooldownUntil || now - _lastReconcileEnd < _options.DriftSettle)
        {
            return;
        }

        var plan = ReconcilePlanner.Plan(_catalog, _desired, observed);
        if (plan.Steps.Any(s => s is StartServicesStep or StopServicesStep))
        {
            await StartApplyAsync(auto: true).ConfigureAwait(false);
        }
    }

    private void ShowObserved(ObservedState observed)
    {
        _observed = observed;
        foreach (var card in Cards.Append(Hub))
        {
            card.ApplyObserved(AppStateCalculator.Calculate(card.Definition, observed.Containers), observed.DockerAvailable);
        }

        if (!_initialized)
        {
            _desired = DesiredState.FromObserved(_catalog, observed);
            SyncSwitchesFromDesired();
            _initialized = true;
            IsLoading = false;
        }

        DockerStatus = _transition ?? (observed.DockerAvailable ? DockerStatus.On : DockerStatus.Off);
        Summary = BuildSummary();
    }

    private void SyncSwitchesFromDesired()
    {
        foreach (var card in Cards)
        {
            var s = _desired.For(card.Id);
            card.SetSwitches(s.Running, s.Monitoring);
        }

        Summary = BuildSummary();
    }

    private string BuildSummary()
    {
        if (DockerStatus is DockerStatus.Off or DockerStatus.Unknown)
        {
            return "Everything is off \u00B7 Docker is stopped";
        }

        var running = Cards.Count(c => c.IsActive);
        var monitored = Cards.Count(c => c.IsMonitoring);
        var apps = running switch
        {
            0 => "No apps running",
            1 => "1 app running",
            _ => $"{running} apps running",
        };
        return monitored == 0 ? apps : $"{apps} \u00B7 monitoring {monitored}";
    }

    private void LogResult(ReconcileResult result, bool auto)
    {
        var origin = auto ? "drift correction" : "user request";
        _log.LogInfo($"reconcile ({origin}) finished: converged={result.Converged}, passes={result.Passes}, failures={result.Failures.Count}");
        foreach (var failure in result.Failures)
        {
            _log.LogError($"step {failure.Step.Key} failed: {failure.Message}");
        }

        foreach (var note in result.Notes)
        {
            _log.LogInfo($"note: {note}");
        }
    }

    private void ShowResult(ReconcileResult? result, string? crash)
    {
        // Info notices describe the current situation; replace them every run.
        foreach (var info in Notices.Where(n => n.Kind == NoticeKind.Info).ToList())
        {
            Notices.Remove(info);
        }

        if (crash is not null)
        {
            Notify(NoticeKind.Error, $"Something went wrong: {crash}");
        }

        if (result is null)
        {
            return;
        }

        foreach (var failure in result.Failures)
        {
            Notify(NoticeKind.Error, $"{failure.Step.Description} failed: {failure.Message}");
        }

        foreach (var note in result.Notes)
        {
            Notify(NoticeKind.Info, note);
        }
    }

    private void Notify(NoticeKind kind, string text)
    {
        if (Notices.Any(n => n.Text == text))
        {
            return;
        }

        Notices.Add(new NoticeViewModel(kind, text, n => _ui.Post(() => Notices.Remove(n))));
        while (Notices.Count > MaxNotices)
        {
            Notices.RemoveAt(0);
        }
    }

    private void OnProgress(object? sender, ReconcileProgress p)
    {
        var line = $"pass {p.Pass} step {p.StepIndex + 1}/{p.StepCount} {p.Step.Key}: {p.State}";
        if (p.State == StepState.Failed)
        {
            _log.LogError($"{line} - {p.Error}"); // also when a later pass succeeds, so flaky steps leave a trace
        }
        else
        {
            _log.LogInfo(line);
        }

        ShowProgress(p);
    }

    private void ShowProgress(ReconcileProgress p) => _ui.Post(() =>
    {
        var started = p.State == StepState.Started;
        ProgressText = started ? p.Step.Description + "\u2026" : ProgressText;
        ProgressValue = p.StepCount == 0 ? 0 : (p.StepIndex + (started ? 0.5 : 1.0)) / p.StepCount;

        switch (p.Step)
        {
            case StartDockerStep:
                _transition = started ? DockerStatus.Starting : null;
                DockerStatus = started ? DockerStatus.Starting : DockerStatus.On;
                break;
            case StopDockerStep:
                _transition = started ? DockerStatus.Stopping : null;
                DockerStatus = started ? DockerStatus.Stopping : DockerStatus.Off;
                break;
            case StartServicesStep start:
                SetBusy(start.App.Id, started ? "Starting\u2026" : null);
                break;
            case StopServicesStep stop:
                SetBusy(stop.App.Id, started ? "Stopping\u2026" : null);
                break;
        }
    });

    private void SetBusy(string appId, string? text)
    {
        if (_byId.TryGetValue(appId, out var card))
        {
            card.BusyText = text;
        }
    }

    private static TaskCompletionSource Completed()
    {
        var tcs = new TaskCompletionSource();
        tcs.SetResult();
        return tcs;
    }

    private async Task WatchEventsAsync(ChannelWriter<bool> trigger, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var _ in _engine.WatchEventsAsync(cancellationToken).ConfigureAwait(false))
                {
                    trigger.TryWrite(true);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Docker is not running (yet); the poll shows that, and we reconnect below.
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task PollAsync(ChannelWriter<bool> trigger, CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(_options.PollInterval);
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                trigger.TryWrite(true);
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}
