using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Docker;

public enum AppPhase
{
    /// <summary>No containers exist yet (never deployed, or removed).</summary>
    NotDeployed,

    /// <summary>All app containers exist and are stopped.</summary>
    Stopped,

    /// <summary>Containers are up but at least one has not passed its healthcheck yet.</summary>
    Starting,

    /// <summary>Every app service is running (and healthy where a healthcheck exists).</summary>
    Running,

    /// <summary>Some services run and others do not, a container restarts, or a healthcheck fails.</summary>
    Degraded,
}

/// <summary>What is actually happening to an app right now, derived from its containers.</summary>
public sealed record AppRuntimeState(AppPhase Phase, bool MonitoringRunning, IReadOnlyList<string> Problems)
{
    public static AppRuntimeState Unknown { get; } = new(AppPhase.NotDeployed, false, []);
}

/// <summary>Pure function from the catalog entry and the observed containers to <see cref="AppRuntimeState"/>.</summary>
public static class AppStateCalculator
{
    public static AppRuntimeState Calculate(AppDefinition app, IEnumerable<ContainerInfo> containers)
    {
        var byService = containers
            .Where(c => string.Equals(c.Project, app.ComposeProject, StringComparison.Ordinal) && c.Service is not null)
            .GroupBy(c => c.Service!)
            .ToDictionary(g => g.Key, g => g.ToList());

        var problems = new List<string>();
        var appContainers = app.AppServices.Select(s => (s.Name, Found: byService.GetValueOrDefault(s.Name))).ToList();

        var monitoring = app.MonitoringServices.ToList();
        var monitoringRunning = monitoring.Count > 0
            && monitoring.All(s => byService.GetValueOrDefault(s.Name)?.Any(c => c.Status == ContainerStatus.Running) == true);

        if (appContainers.All(x => x.Found is null))
        {
            return new AppRuntimeState(AppPhase.NotDeployed, monitoringRunning, problems);
        }

        var running = 0;
        var stopped = 0;
        var starting = 0;

        foreach (var (name, found) in appContainers)
        {
            if (found is null)
            {
                problems.Add($"service '{name}' has no container");
                continue;
            }

            var state = found.Select(Classify).Max();
            switch (state)
            {
                case Health.Running:
                    running++;
                    break;
                case Health.Starting:
                    starting++;
                    break;
                case Health.Stopped:
                    stopped++;
                    break;
                default:
                    problems.Add($"service '{name}' is {(state == Health.Unhealthy ? "unhealthy" : "restarting or dead")}");
                    break;
            }
        }

        var total = appContainers.Count;
        var phase = (running, starting, stopped, problems.Count) switch
        {
            (_, _, _, > 0) => AppPhase.Degraded,
            var (r, _, _, _) when r == total => AppPhase.Running,
            var (_, _, s, _) when s == total => AppPhase.Stopped,
            (_, > 0, 0, _) => AppPhase.Starting,
            _ => AppPhase.Degraded,
        };

        if (phase == AppPhase.Degraded && problems.Count == 0)
        {
            problems.Add("only some services are running");
        }

        return new AppRuntimeState(phase, monitoringRunning, problems);
    }

    // Ordered by severity so Max() picks the worst container of a service.
    private enum Health
    {
        Stopped,
        Running,
        Starting,
        Unhealthy,
        Broken,
    }

    private static Health Classify(ContainerInfo c) => c.Status switch
    {
        ContainerStatus.Running when c.Health == ContainerHealth.Unhealthy => Health.Unhealthy,
        ContainerStatus.Running when c.Health == ContainerHealth.Starting => Health.Starting,
        ContainerStatus.Running => Health.Running,
        ContainerStatus.Created or ContainerStatus.Exited or ContainerStatus.Paused => Health.Stopped,
        _ => Health.Broken,
    };
}
