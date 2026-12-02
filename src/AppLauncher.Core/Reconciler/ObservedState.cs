using AppLauncher.Core.Docker;

namespace AppLauncher.Core.Reconciler;

/// <summary>What Docker reports right now. With Docker unavailable no container is running.</summary>
public sealed record ObservedState(bool DockerAvailable, IReadOnlyList<ContainerInfo> Containers)
{
    public static ObservedState DockerDown { get; } = new(false, []);
}
