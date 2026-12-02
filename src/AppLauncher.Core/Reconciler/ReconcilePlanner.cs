using AppLauncher.Core.Catalog;
using AppLauncher.Core.Docker;

namespace AppLauncher.Core.Reconciler;

/// <summary>
/// The decision logic of the launcher, as a pure function.
/// <code>
/// Docker needed = any(Running) OR any(Monitoring)
/// Hub needed    = any(Monitoring)
/// App services  = running iff Running; monitoring sidecars = running iff Monitoring
/// </code>
/// Step order: sync scrape targets, [start Docker], stop what must not run, start the hub, start apps, [stop Docker].
/// </summary>
public static class ReconcilePlanner
{
    public static ReconcilePlan Plan(AppCatalog catalog, DesiredState desired, ObservedState observed)
    {
        var needsDocker = desired.NeedsDocker(catalog);
        var needsHub = desired.NeedsHub(catalog);

        var targets = PlanTargets(catalog, desired, observed);

        if (!observed.DockerAvailable && !needsDocker)
        {
            // nothing can be running without Docker, nothing is wanted; stale targets may still need removing
            return targets is null ? ReconcilePlan.Empty : new ReconcilePlan([targets], []);
        }

        var steps = new List<PlanStep>();
        if (targets is not null)
        {
            steps.Add(targets); // files first: Prometheus then starts with the right targets
        }

        var notes = new List<string>();
        var stops = new List<PlanStep>();
        var starts = new List<PlanStep>();

        if (!observed.DockerAvailable)
        {
            steps.Add(new StartDockerStep());
        }

        // Docker not answering means no container runs. After it starts, some may come back through
        // their restart policy; the next pass sees and stops those.
        var containers = observed.DockerAvailable ? observed.Containers : [];
        var deployUnknown = !observed.DockerAvailable;

        foreach (var app in catalog.Apps)
        {
            var switches = desired.For(app.Id);
            var wanted = new HashSet<string>();
            if (switches.Running)
            {
                wanted.UnionWith(app.AppServices.Select(s => s.Name));
            }

            if (switches.Monitoring)
            {
                wanted.UnionWith(app.MonitoringServices.Select(s => s.Name));
            }

            Diff(app, wanted, containers, deployUnknown, starts, stops, notes);
        }

        var hubWanted = needsHub ? catalog.Hub.Services.Select(s => s.Name).ToHashSet() : [];
        var hubStarts = new List<PlanStep>();
        Diff(catalog.Hub, hubWanted, containers, deployUnknown, hubStarts, stops, notes);

        steps.AddRange(stops);
        steps.AddRange(hubStarts);
        steps.AddRange(starts);

        if (observed.DockerAvailable && !needsDocker)
        {
            var foreign = containers.Count(c => c.Status is ContainerStatus.Running or ContainerStatus.Restarting && !IsManaged(catalog, c));
            if (foreign > 0)
            {
                notes.Add($"Docker stays on: {foreign} running container(s) do not belong to any launcher app");
            }
            else
            {
                steps.Add(new StopDockerStep());
            }
        }

        return new ReconcilePlan(steps, notes);
    }

    /// <summary>A target is registered exactly while its app's Monitoring switch is on.</summary>
    private static SyncTargetsStep? PlanTargets(AppCatalog catalog, DesiredState desired, ObservedState observed)
    {
        if (observed.RegisteredTargets is null)
        {
            return null; // targets are not managed in this setup
        }

        var wanted = catalog.Apps.Where(a => a.Metrics is not null && desired.For(a.Id).Monitoring).ToList();
        var register = wanted.Where(a => !observed.RegisteredTargets.Contains(a.Id)).ToList();
        var unregister = observed.RegisteredTargets.Where(id => wanted.All(a => a.Id != id)).Order(StringComparer.Ordinal).ToList();
        return register.Count == 0 && unregister.Count == 0 ? null : new SyncTargetsStep(register, unregister);
    }

    private static void Diff(
        AppDefinition app,
        HashSet<string> wanted,
        IReadOnlyList<ContainerInfo> containers,
        bool deployUnknown,
        List<PlanStep> starts,
        List<PlanStep> stops,
        List<string> notes)
    {
        var mine = containers.Where(c => c.Project == app.ComposeProject && c.Service is not null).ToList();
        var up = mine.Where(IsUp).Select(c => c.Service!).ToHashSet();
        var existing = mine.Select(c => c.Service!).ToHashSet();

        var toStart = new List<string>();
        var toStop = new List<string>();

        foreach (var service in app.Services.Select(s => s.Name))
        {
            if (wanted.Contains(service))
            {
                if (up.Contains(service))
                {
                    continue;
                }

                if (!deployUnknown && !existing.Contains(service))
                {
                    notes.Add($"{app.DisplayName}: service '{service}' has no container yet; it is created by the app's own deploy");
                    continue;
                }

                toStart.Add(service);
            }
            else if (up.Contains(service))
            {
                toStop.Add(service);
            }
        }

        if (toStart.Count > 0)
        {
            starts.Add(new StartServicesStep(app, toStart));
        }

        if (toStop.Count > 0)
        {
            stops.Add(new StopServicesStep(app, toStop));
        }
    }

    private static bool IsUp(ContainerInfo c) => c.Status is ContainerStatus.Running or ContainerStatus.Restarting or ContainerStatus.Paused;

    private static bool IsManaged(AppCatalog catalog, ContainerInfo c) =>
        c.Project is not null
        && (c.Project == catalog.Hub.ComposeProject || catalog.Apps.Any(a => a.ComposeProject == c.Project));
}
