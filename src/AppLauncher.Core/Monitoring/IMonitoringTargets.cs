using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Monitoring;

/// <summary>The scrape targets the launcher manages for the hub's Prometheus.</summary>
public interface IMonitoringTargets
{
    /// <summary>Ids of the apps whose target is registered right now.</summary>
    Task<IReadOnlySet<string>> ListAsync(CancellationToken cancellationToken = default);

    Task RegisterAsync(AppDefinition app, CancellationToken cancellationToken = default);

    Task UnregisterAsync(string appId, CancellationToken cancellationToken = default);
}
