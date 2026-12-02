using AppLauncher.Core.Catalog;
using AppLauncher.Core.Docker;

namespace AppLauncher.Core.Reconciler;

/// <summary>The two switches the user controls for one app.</summary>
public readonly record struct AppSwitches(bool Running, bool Monitoring)
{
    public static AppSwitches Off => default;
}

/// <summary>What the user wants: the switches of every app. Immutable; apps not listed are off.</summary>
public sealed class DesiredState
{
    private readonly IReadOnlyDictionary<string, AppSwitches> _switches;

    public DesiredState(IReadOnlyDictionary<string, AppSwitches> switches)
    {
        _switches = switches;
    }

    public static DesiredState AllOff { get; } = new(new Dictionary<string, AppSwitches>());

    public IReadOnlyDictionary<string, AppSwitches> Switches => _switches;

    public AppSwitches For(string appId) => _switches.GetValueOrDefault(appId);

    public DesiredState With(string appId, AppSwitches switches)
    {
        var copy = new Dictionary<string, AppSwitches>(_switches) { [appId] = switches };
        return new DesiredState(copy);
    }

    /// <summary>Docker has to run when any app runs or is monitored.</summary>
    public bool NeedsDocker(AppCatalog catalog) => catalog.Apps.Any(a => For(a.Id) is { Running: true } or { Monitoring: true });

    /// <summary>The hub (Prometheus, Loki, Alloy, Grafana) has to run when any app is monitored.</summary>
    public bool NeedsHub(AppCatalog catalog) => catalog.Apps.Any(a => For(a.Id).Monitoring);

    /// <summary>
    /// The state that matches what is running right now, so the launcher starts without changing
    /// anything: an app is "running" unless it is stopped or not deployed, and "monitored" when its
    /// monitoring sidecars run, or when the hub runs and the app's scrape target is registered (apps
    /// that expose metrics themselves have no sidecar). Targets left over while nothing runs are stale.
    /// </summary>
    public static DesiredState FromObserved(AppCatalog catalog, ObservedState observed)
    {
        var map = new Dictionary<string, AppSwitches>();
        var hubUp = observed.DockerAvailable
            && observed.Containers.Any(c => c.Project == catalog.Hub.ComposeProject && c.Status == ContainerStatus.Running);
        foreach (var app in catalog.Apps)
        {
            var state = AppStateCalculator.Calculate(app, observed.Containers);
            var running = state.Phase is AppPhase.Running or AppPhase.Starting or AppPhase.Degraded;
            var registered = hubUp && observed.RegisteredTargets?.Contains(app.Id) == true;
            map[app.Id] = new AppSwitches(running, state.MonitoringRunning || registered);
        }

        return new DesiredState(map);
    }
}
