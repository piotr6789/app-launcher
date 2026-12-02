using AppLauncher.Core.Catalog;
using AppLauncher.Core.Compose;
using AppLauncher.Core.Docker;

namespace AppLauncher.Docker.Tests;

/// <summary>
/// Runs against the real Docker Engine with a throw-away compose project (busybox, no ports, no
/// volumes). Skipped automatically when Docker or the busybox image is not available.
/// </summary>
public sealed class DockerIntegrationTests : IAsyncLifetime
{
    private const string Compose = """
        services:
          web:
            image: busybox
            command: ["sleep", "600"]
          sidecar:
            image: busybox
            command: ["sleep", "600"]
        """;

    private readonly string _project = "al-it-" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "al-it-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly DockerEngine _engine = new();
    private readonly CliProcessRunner _processes = new();
    private bool _available;

    private AppDefinition App => new()
    {
        Id = "it",
        DisplayName = "Integration",
        RepoPath = _dir,
        ComposeProject = _project,
        Services = [new ServiceDefinition("web"), new ServiceDefinition("sidecar", ServiceRole.Monitoring)],
    };

    public async ValueTask InitializeAsync()
    {
        _available = await _engine.IsAvailableAsync();
        if (!_available)
        {
            return;
        }

        var images = await _processes.RunAsync("docker", ["image", "inspect", "busybox"], null, new Dictionary<string, string>());
        if (!images.Succeeded)
        {
            _available = false;
            return;
        }

        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "docker-compose.yml"), Compose);
        var up = await Compose_("up", "-d", "--no-build");
        Assert.True(up.Succeeded, up.StandardError);
    }

    public async ValueTask DisposeAsync()
    {
        if (_available)
        {
            await Compose_("down", "--remove-orphans", "--timeout", "1");
        }

        _engine.Dispose();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public async Task ListContainers_ReturnsComposeProjectContainers()
    {
        Assert.SkipUnless(_available, "Docker or the busybox image is not available");

        var containers = await _engine.ListContainersAsync(_project, TestContext.Current.CancellationToken);

        Assert.Equal(["sidecar", "web"], containers.Select(c => c.Service).Order());
        Assert.All(containers, c => Assert.Equal(ContainerStatus.Running, c.Status));
        Assert.All(containers, c => Assert.Equal(_project, c.Project));
    }

    [Fact]
    public async Task StopAndStart_TogglesOnlyTheRequestedServices_AndStateFollows()
    {
        Assert.SkipUnless(_available, "Docker or the busybox image is not available");
        var ct = TestContext.Current.CancellationToken;
        var runner = new ComposeRunner(_processes);

        await runner.StopAsync(App, ["sidecar"], ct);
        var afterSidecarStop = AppStateCalculator.Calculate(App, await _engine.ListContainersAsync(_project, ct));
        Assert.Equal(AppPhase.Running, afterSidecarStop.Phase);
        Assert.False(afterSidecarStop.MonitoringRunning);

        await runner.StopAsync(App, ["web"], ct);
        var stopped = AppStateCalculator.Calculate(App, await _engine.ListContainersAsync(_project, ct));
        Assert.Equal(AppPhase.Stopped, stopped.Phase);

        await runner.StartAsync(App, cancellationToken: ct);
        var started = AppStateCalculator.Calculate(App, await _engine.ListContainersAsync(_project, ct));
        Assert.Equal(AppPhase.Running, started.Phase);
        Assert.True(started.MonitoringRunning);
    }

    [Fact]
    public async Task WatchEvents_ReportsStopOfAProjectContainer()
    {
        Assert.SkipUnless(_available, "Docker or the busybox image is not available");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(30));
        var runner = new ComposeRunner(_processes);

        var watcher = Task.Run(
            async () =>
            {
                await foreach (var e in _engine.WatchEventsAsync(cts.Token))
                {
                    if (e.Project == _project && e.Service == "web" && e.Action is "die" or "stop")
                    {
                        return e;
                    }
                }

                return null;
            },
            cts.Token);

        await Task.Delay(500, cts.Token); // let the event stream attach
        await runner.StopAsync(App, ["web"], cts.Token);

        var received = await watcher;
        Assert.NotNull(received);
        Assert.Equal("web", received.Service);
    }

    [Fact]
    public async Task ListContainers_UnknownProject_IsEmpty()
    {
        Assert.SkipUnless(_available, "Docker or the busybox image is not available");

        var containers = await _engine.ListContainersAsync("al-no-such-project", TestContext.Current.CancellationToken);

        Assert.Empty(containers);
    }

    private Task<ProcessResult> Compose_(params string[] args) =>
        _processes.RunAsync(
            "docker",
            ["compose", "-p", _project, "-f", Path.Combine(_dir, "docker-compose.yml"), .. args],
            _dir,
            new Dictionary<string, string>());
}
