using AppLauncher.Core.Docker;

namespace AppLauncher.Docker;

/// <summary>Translates raw Docker Engine strings into the launcher's types.</summary>
public static class ContainerMapping
{
    public const string ProjectLabel = "com.docker.compose.project";
    public const string ServiceLabel = "com.docker.compose.service";
    public const string OneOffLabel = "com.docker.compose.oneoff";

    public static ContainerStatus ParseStatus(string? state) => state?.ToLowerInvariant() switch
    {
        "created" => ContainerStatus.Created,
        "running" => ContainerStatus.Running,
        "paused" => ContainerStatus.Paused,
        "restarting" => ContainerStatus.Restarting,
        "exited" => ContainerStatus.Exited,
        "dead" => ContainerStatus.Dead,
        _ => ContainerStatus.Unknown,
    };

    /// <summary>Reads the health from a status text such as "Up 3 minutes (healthy)" or "Up 5 seconds (health: starting)".</summary>
    public static ContainerHealth ParseHealth(string? statusText)
    {
        if (string.IsNullOrEmpty(statusText))
        {
            return ContainerHealth.None;
        }

        if (statusText.Contains("(unhealthy)", StringComparison.OrdinalIgnoreCase))
        {
            return ContainerHealth.Unhealthy;
        }

        if (statusText.Contains("(healthy)", StringComparison.OrdinalIgnoreCase))
        {
            return ContainerHealth.Healthy;
        }

        return statusText.Contains("(health: starting)", StringComparison.OrdinalIgnoreCase)
            ? ContainerHealth.Starting
            : ContainerHealth.None;
    }
}
