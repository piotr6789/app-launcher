namespace AppLauncher.Core.Reconciler;

/// <summary>Ordered steps that move the observed state towards the desired one, plus things the launcher cannot fix.</summary>
public sealed record ReconcilePlan(IReadOnlyList<PlanStep> Steps, IReadOnlyList<string> Notes)
{
    public static ReconcilePlan Empty { get; } = new([], []);

    public bool IsEmpty => Steps.Count == 0;
}
