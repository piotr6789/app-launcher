namespace AppLauncher.Core.Catalog;

/// <summary>What a compose service is for, so the launcher knows which switch controls it.</summary>
public enum ServiceRole
{
    /// <summary>Part of the app itself (controlled by the Running switch).</summary>
    App,

    /// <summary>A sidecar that only exists for monitoring, e.g. a metrics exporter (Monitoring switch).</summary>
    Monitoring,
}

/// <summary>One compose service of an app.</summary>
public sealed record ServiceDefinition(string Name, ServiceRole Role = ServiceRole.App);

/// <summary>
/// An application (or the monitoring hub) the launcher can control. It is a Docker Compose project
/// that lives in its own repository and is deployed by its own pipeline; the launcher only starts
/// and stops the existing containers.
/// </summary>
public sealed record AppDefinition
{
    /// <summary>Stable identifier, used in the UI state and in logs.</summary>
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    public string Description { get; init; } = string.Empty;

    /// <summary>Repository folder; also the working directory for <c>docker compose</c>.</summary>
    public required string RepoPath { get; init; }

    /// <summary>Compose file path relative to <see cref="RepoPath"/>.</summary>
    public string ComposeFile { get; init; } = "docker-compose.yml";

    /// <summary>The Compose project name (<c>-p</c>), which labels every container of the app.</summary>
    public required string ComposeProject { get; init; }

    /// <summary>Name of the environment variable that holds the production folder, e.g. INVOICES_HOME.</summary>
    public string? HomeVariable { get; init; }

    /// <summary>Production folder with <c>.env</c> and data. Never read by the launcher, only passed on.</summary>
    public string? HomePath { get; init; }

    /// <summary>Pass <c>HomePath/.env</c> to compose with <c>--env-file</c> (needed by the monitoring hub).</summary>
    public bool PassEnvFile { get; init; }

    /// <summary>Optional local address the UI offers as an "Open" button (e.g. http://localhost:8000).</summary>
    public string? Url { get; init; }

    /// <summary>Prometheus scrape target registered while the Monitoring switch is on (apps only).</summary>
    public MetricsTarget? Metrics { get; init; }

    /// <summary>
    /// Hub only: folder the hub's Prometheus reads launcher-managed scrape targets from. It is a
    /// bind mount of the hub's production folder, so it survives hub redeployments.
    /// </summary>
    public string? TargetsPath { get; init; }

    public required IReadOnlyList<ServiceDefinition> Services { get; init; }

    public IEnumerable<ServiceDefinition> AppServices => Services.Where(s => s.Role == ServiceRole.App);

    public IEnumerable<ServiceDefinition> MonitoringServices => Services.Where(s => s.Role == ServiceRole.Monitoring);
}
