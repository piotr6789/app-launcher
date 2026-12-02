using AppLauncher.Core.Docker;

namespace AppLauncher.Core.Reconciler;

/// <summary>What Docker reports right now. With Docker unavailable no container is running.</summary>
/// <param name="DockerAvailable">Whether the Docker engine answers.</param>
/// <param name="Containers">Containers Docker lists.</param>
/// <param name="RegisteredTargets">App ids whose scrape target is registered; null when targets are not managed.</param>
public sealed record ObservedState(bool DockerAvailable, IReadOnlyList<ContainerInfo> Containers, IReadOnlySet<string>? RegisteredTargets = null)
{
    public static ObservedState DockerDown { get; } = new(false, []);
}
