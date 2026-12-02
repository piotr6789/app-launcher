namespace AppLauncher.Core.Reconciler;

/// <summary>Starts and stops Docker itself (Docker Desktop). Implemented in stage 3.</summary>
public interface IDockerDesktop
{
    /// <summary>Starts Docker (minimized if possible) and returns once the engine answers. Idempotent.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Stops Docker and returns once the engine no longer answers. Idempotent.</summary>
    Task StopAsync(CancellationToken cancellationToken = default);
}
