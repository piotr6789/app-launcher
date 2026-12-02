using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Reconciler;

/// <summary>One action of a reconcile plan.</summary>
public abstract record PlanStep
{
    /// <summary>Human-readable text for loaders and logs.</summary>
    public abstract string Description { get; }

    /// <summary>Compact stable identifier, handy in tests and logs.</summary>
    public abstract string Key { get; }
}

/// <summary>Registers or removes Prometheus scrape targets. Needs no Docker: it only writes files.</summary>
public sealed record SyncTargetsStep(IReadOnlyList<AppDefinition> Register, IReadOnlyList<string> Unregister) : PlanStep
{
    public override string Description => "Updating monitoring targets";

    public override string Key => $"targets:{string.Join(string.Empty, Register.Select(a => "+" + a.Id))}{string.Join(string.Empty, Unregister.Select(id => "-" + id))}";
}

public sealed record StartDockerStep : PlanStep
{
    public override string Description => "Starting Docker";

    public override string Key => "start-docker";
}

public sealed record StopDockerStep : PlanStep
{
    public override string Description => "Stopping Docker";

    public override string Key => "stop-docker";
}

public sealed record StartServicesStep(AppDefinition App, IReadOnlyList<string> Services) : PlanStep
{
    public override string Description => $"Starting {App.DisplayName} ({string.Join(", ", Services)})";

    public override string Key => $"start:{App.Id}:{string.Join(',', Services)}";
}

public sealed record StopServicesStep(AppDefinition App, IReadOnlyList<string> Services) : PlanStep
{
    public override string Description => $"Stopping {App.DisplayName} ({string.Join(", ", Services)})";

    public override string Key => $"stop:{App.Id}:{string.Join(',', Services)}";
}
