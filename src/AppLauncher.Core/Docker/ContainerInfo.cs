namespace AppLauncher.Core.Docker;

public enum ContainerStatus
{
    Unknown,
    Created,
    Running,
    Paused,
    Restarting,
    Exited,
    Dead,
}

public enum ContainerHealth
{
    /// <summary>The container defines no healthcheck.</summary>
    None,
    Starting,
    Healthy,
    Unhealthy,
}

/// <summary>A container as reported by the Docker Engine, reduced to what the launcher needs.</summary>
public sealed record ContainerInfo(
    string Id,
    string Name,
    string? Project,
    string? Service,
    ContainerStatus Status,
    ContainerHealth Health);

/// <summary>A container lifecycle event (start, stop, die, health_status, ...).</summary>
public sealed record ContainerEvent(string Action, string ContainerId, string? Project, string? Service, DateTimeOffset Time);
