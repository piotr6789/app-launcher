namespace AppLauncher.Core.Docker;

/// <summary>Read-only view of the Docker Engine: availability, containers and their events.</summary>
public interface IDockerEngine
{
    /// <summary>True when the engine answers; false (never throws) when Docker is not running.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists containers (including stopped ones) of one compose project, or all when null.</summary>
    Task<IReadOnlyList<ContainerInfo>> ListContainersAsync(string? composeProject = null, CancellationToken cancellationToken = default);

    /// <summary>Streams container events until cancelled.</summary>
    IAsyncEnumerable<ContainerEvent> WatchEventsAsync(CancellationToken cancellationToken = default);
}
