using AppLauncher.Core.Catalog;
using AppLauncher.Core.Compose;
using AppLauncher.Core.Docker;
using AppLauncher.Core.Monitoring;
using AppLauncher.Core.Reconciler;

namespace AppLauncher.Core.Tests.Support;

/// <summary>
/// An in-memory Docker: engine, compose and Docker Desktop in one object, so the reconciler can be
/// tested end to end without touching the real machine. Compose start/stop and Docker start/stop
/// change the containers the way the real thing does.
/// </summary>
internal sealed class FakeWorld : IDockerEngine, IComposeRunner, IDockerDesktop, IMonitoringTargets
{
    private readonly Dictionary<(string Project, string Service), ContainerStatus> _containers = [];
    private readonly HashSet<(string Project, string Service)> _restartOnDockerStart = [];

    public FakeWorld(AppCatalog catalog)
    {
        Catalog = catalog;
        foreach (var app in catalog.Apps.Append(catalog.Hub))
        {
            foreach (var service in app.Services)
            {
                _containers[(app.ComposeProject, service.Name)] = ContainerStatus.Exited;
            }
        }
    }

    public AppCatalog Catalog { get; }

    public bool DockerAvailable { get; set; }

    /// <summary>App ids whose scrape target is registered (the hub's targets folder).</summary>
    public HashSet<string> Targets { get; } = [];

    /// <summary>Every operation in order, e.g. "start-docker", "stop:offers:agent,bot".</summary>
    public List<string> Log { get; } = [];

    /// <summary>When set, the next compose or Docker call fails with this message (then clears).</summary>
    public string? FailNext { get; set; }

    /// <summary>Predicate over a step key: matching calls fail every time.</summary>
    public Func<string, bool>? FailWhen { get; set; }

    /// <summary>Awaited inside every compose call; tests use it to hold a run open.</summary>
    public Func<string, Task>? OnStep { get; set; }

    /// <summary>Makes listing containers throw, simulating an engine that breaks mid-run.</summary>
    public bool ListThrows { get; set; }

    public static AppCatalog DefaultCatalog { get; } = new(
        [
            new AppDefinition
            {
                Id = "invoices", DisplayName = "Invoices", RepoPath = "r", ComposeProject = "inv",
                Metrics = new MetricsTarget("inv-app:8000", "inv", "inv"),
                Services = [new ServiceDefinition("app")],
            },
            new AppDefinition
            {
                Id = "offers", DisplayName = "Offers", RepoPath = "r", ComposeProject = "off",
                Metrics = new MetricsTarget("off-metrics:9101", "off", "off"),
                Services = [new ServiceDefinition("agent"), new ServiceDefinition("bot"), new ServiceDefinition("metrics", ServiceRole.Monitoring)],
            },
        ],
        new AppDefinition
        {
            Id = "hub",
            DisplayName = "Hub",
            RepoPath = "r",
            ComposeProject = "mon",
            Services = [new ServiceDefinition("prometheus"), new ServiceDefinition("grafana")],
        });

    public void Set(string project, string service, ContainerStatus status) => _containers[(project, service)] = status;

    public void RunApp(string appId, bool monitoring = false)
    {
        var app = Catalog.Find(appId) ?? Catalog.Hub;
        foreach (var s in app.Services.Where(s => s.Role == ServiceRole.App || monitoring))
        {
            Set(app.ComposeProject, s.Name, ContainerStatus.Running);
        }
    }

    public void RunHub() => RunApp(Catalog.Hub.Id);

    public void RestartsWithDocker(string project, string service) => _restartOnDockerStart.Add((project, service));

    public void Remove(string project, string service) => _containers.Remove((project, service));

    public void AddForeignContainer(ContainerStatus status = ContainerStatus.Running) =>
        _containers[("someone-elses-project", "web")] = status;

    public bool IsRunning(string project, string service) =>
        _containers.TryGetValue((project, service), out var s) && s == ContainerStatus.Running;

    public bool AppRunning(string appId) =>
        Catalog.Find(appId)!.AppServices.All(s => IsRunning(Catalog.Find(appId)!.ComposeProject, s.Name));

    public bool MonitoringRunning(string appId)
    {
        var app = Catalog.Find(appId)!;
        return app.MonitoringServices.All(s => IsRunning(app.ComposeProject, s.Name));
    }

    public bool HubRunning() => Catalog.Hub.Services.All(s => IsRunning(Catalog.Hub.ComposeProject, s.Name));

    public bool HubAnyRunning() => Catalog.Hub.Services.Any(s => IsRunning(Catalog.Hub.ComposeProject, s.Name));

    public bool AnyAppServiceRunning(string appId) =>
        Catalog.Find(appId)!.AppServices.Any(s => IsRunning(Catalog.Find(appId)!.ComposeProject, s.Name));

    // ---- IDockerEngine
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) => Task.FromResult(DockerAvailable);

    public Task<IReadOnlyList<ContainerInfo>> ListContainersAsync(string? composeProject = null, CancellationToken cancellationToken = default)
    {
        if (ListThrows)
        {
            throw new IOException("pipe broke");
        }

        IReadOnlyList<ContainerInfo> list = DockerAvailable
            ? _containers
                .Where(kv => composeProject is null || kv.Key.Project == composeProject)
                .Select(kv => new ContainerInfo($"{kv.Key.Project}-{kv.Key.Service}", $"{kv.Key.Project}-{kv.Key.Service}-1", kv.Key.Project, kv.Key.Service, kv.Value, ContainerHealth.None))
                .ToList()
            : [];
        return Task.FromResult(list);
    }

    public async IAsyncEnumerable<ContainerEvent> WatchEventsAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield break;
    }

    // ---- IMonitoringTargets
    public Task<IReadOnlySet<string>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<string>>(Targets.ToHashSet());

    public Task RegisterAsync(AppDefinition app, CancellationToken cancellationToken = default)
    {
        Record($"register:{app.Id}");
        Targets.Add(app.Id);
        return Task.CompletedTask;
    }

    public Task UnregisterAsync(string appId, CancellationToken cancellationToken = default)
    {
        Record($"unregister:{appId}");
        Targets.Remove(appId);
        return Task.CompletedTask;
    }

    // ---- IComposeRunner
    public Task StartAsync(AppDefinition app, IReadOnlyCollection<string>? services = null, CancellationToken cancellationToken = default) =>
        Compose("start", app, services, ContainerStatus.Running, cancellationToken);

    public Task StopAsync(AppDefinition app, IReadOnlyCollection<string>? services = null, CancellationToken cancellationToken = default) =>
        Compose("stop", app, services, ContainerStatus.Exited, cancellationToken);

    // ---- IDockerDesktop
    Task IDockerDesktop.StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Record("start-docker");
        DockerAvailable = true;
        foreach (var key in _restartOnDockerStart.Where(_containers.ContainsKey))
        {
            _containers[key] = ContainerStatus.Running;
        }

        return Task.CompletedTask;
    }

    Task IDockerDesktop.StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Record("stop-docker");
        DockerAvailable = false;
        foreach (var key in _containers.Keys.ToList())
        {
            _containers[key] = ContainerStatus.Exited;
        }

        return Task.CompletedTask;
    }

    private async Task Compose(string verb, AppDefinition app, IReadOnlyCollection<string>? services, ContainerStatus target, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var names = services ?? [.. app.Services.Select(s => s.Name)];
        var key = $"{verb}:{app.Id}:{string.Join(',', names)}";
        Record(key);
        if (OnStep is not null)
        {
            await OnStep(key);
        }

        if (!DockerAvailable)
        {
            throw new ComposeException("Docker is not running");
        }

        foreach (var name in names)
        {
            if (!_containers.ContainsKey((app.ComposeProject, name)))
            {
                throw new ComposeException($"no container for {name}");
            }
        }

        foreach (var name in names)
        {
            _containers[(app.ComposeProject, name)] = target;
        }
    }

    private void Record(string key)
    {
        Log.Add(key);
        if (FailNext is { } message)
        {
            FailNext = null;
            throw new InvalidOperationException(message);
        }

        if (FailWhen?.Invoke(key) == true)
        {
            throw new InvalidOperationException($"{key} failed");
        }
    }
}

internal sealed class ProgressLog : IProgress<ReconcileProgress>
{
    public List<ReconcileProgress> Items { get; } = [];

    public void Report(ReconcileProgress value) => Items.Add(value);
}
