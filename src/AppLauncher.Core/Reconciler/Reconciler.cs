using AppLauncher.Core.Catalog;
using AppLauncher.Core.Compose;
using AppLauncher.Core.Docker;
using AppLauncher.Core.Monitoring;

namespace AppLauncher.Core.Reconciler;

/// <summary>
/// Moves Docker towards a <see cref="DesiredState"/>: observe, plan, execute, and repeat until the
/// plan is empty (or <see cref="MaxPasses"/> is reached). Repeating matters because starting Docker
/// can bring containers back through their restart policy, and because a failed step is retried.
/// </summary>
public sealed class Reconciler(
    AppCatalog catalog,
    IDockerEngine engine,
    IComposeRunner compose,
    IDockerDesktop desktop,
    IMonitoringTargets? targets = null)
{
    public const int MaxPasses = 3;

    public async Task<ReconcileResult> ReconcileAsync(
        DesiredState desired,
        IProgress<ReconcileProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<StepFailure> failures = [];
        IReadOnlyList<string> notes = [];

        for (var pass = 1; pass <= MaxPasses; pass++)
        {
            var observed = await ObserveAsync(cancellationToken).ConfigureAwait(false);
            var plan = ReconcilePlanner.Plan(catalog, desired, observed);
            notes = plan.Notes;

            if (plan.IsEmpty)
            {
                return new ReconcileResult(true, pass - 1, [], notes);
            }

            failures = await ExecuteAsync(plan, pass, progress, cancellationToken).ConfigureAwait(false);
            if (failures.Any(f => f.Step is StartDockerStep))
            {
                return new ReconcileResult(false, pass, failures, notes); // nothing else can work without Docker
            }
        }

        // Last chance: did the final pass converge?
        var final = ReconcilePlanner.Plan(catalog, desired, await ObserveAsync(cancellationToken).ConfigureAwait(false));
        return new ReconcileResult(final.IsEmpty, MaxPasses, final.IsEmpty ? [] : failures, final.Notes);
    }

    private async Task<ObservedState> ObserveAsync(CancellationToken cancellationToken)
    {
        var registered = targets is null ? null : await targets.ListAsync(cancellationToken).ConfigureAwait(false);
        if (!await engine.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            return ObservedState.DockerDown with { RegisteredTargets = registered };
        }

        return new ObservedState(true, await engine.ListContainersAsync(null, cancellationToken).ConfigureAwait(false), registered);
    }

    private async Task<IReadOnlyList<StepFailure>> ExecuteAsync(
        ReconcilePlan plan,
        int pass,
        IProgress<ReconcileProgress>? progress,
        CancellationToken cancellationToken)
    {
        var failures = new List<StepFailure>();
        var count = plan.Steps.Count;

        for (var i = 0; i < count; i++)
        {
            var step = plan.Steps[i];

            // Never switch Docker off while an earlier step failed to stop its containers.
            if (step is StopDockerStep && failures.Any(f => f.Step is not SyncTargetsStep))
            {
                continue;
            }

            progress?.Report(new ReconcileProgress(pass, i, count, step, StepState.Started));
            try
            {
                await RunStepAsync(step, cancellationToken).ConfigureAwait(false);
                progress?.Report(new ReconcileProgress(pass, i, count, step, StepState.Succeeded));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add(new StepFailure(step, ex.Message));
                progress?.Report(new ReconcileProgress(pass, i, count, step, StepState.Failed, ex.Message));
                if (step is StartDockerStep)
                {
                    break;
                }
            }
        }

        return failures;
    }

    private async Task SyncTargetsAsync(SyncTargetsStep step, CancellationToken cancellationToken)
    {
        var store = targets ?? throw new InvalidOperationException("Monitoring targets are not configured");
        foreach (var id in step.Unregister)
        {
            await store.UnregisterAsync(id, cancellationToken).ConfigureAwait(false);
        }

        foreach (var app in step.Register)
        {
            await store.RegisterAsync(app, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task RunStepAsync(PlanStep step, CancellationToken cancellationToken) => step switch
    {
        StartDockerStep => desktop.StartAsync(cancellationToken),
        StopDockerStep => desktop.StopAsync(cancellationToken),
        StartServicesStep s => compose.StartAsync(s.App, [.. s.Services], cancellationToken),
        StopServicesStep s => compose.StopAsync(s.App, [.. s.Services], cancellationToken),
        SyncTargetsStep s => SyncTargetsAsync(s, cancellationToken),
        _ => throw new InvalidOperationException($"Unknown plan step {step.GetType().Name}"),
    };
}
