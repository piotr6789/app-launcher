namespace AppLauncher.Core.Reconciler;

public enum StepState
{
    Started,
    Succeeded,
    Failed,
}

/// <summary>Progress notification for loaders: which step of which pass is in what state.</summary>
public sealed record ReconcileProgress(int Pass, int StepIndex, int StepCount, PlanStep Step, StepState State, string? Error = null);

public sealed record StepFailure(PlanStep Step, string Message);

/// <summary>Outcome of a reconcile run.</summary>
/// <param name="Converged">True when the last observation matched the desired state.</param>
/// <param name="Passes">How many observe-plan-execute rounds ran.</param>
/// <param name="Failures">Steps of the last executed pass that failed (empty when converged).</param>
/// <param name="Notes">Things the launcher cannot fix itself, e.g. an app that was never deployed.</param>
public sealed record ReconcileResult(bool Converged, int Passes, IReadOnlyList<StepFailure> Failures, IReadOnlyList<string> Notes)
{
    public bool Succeeded => Converged && Failures.Count == 0;
}
