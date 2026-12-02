using System.Globalization;
using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Monitoring;

/// <summary>
/// Registers targets as Prometheus file-service-discovery files (<c>launcher-&lt;app id&gt;.yml</c>) in
/// a folder that the hub mounts. Prometheus re-reads the folder every 30 s. Only files with the
/// launcher prefix are ever read or deleted, so targets someone dropped in by hand are left alone.
/// </summary>
public sealed class FileMonitoringTargets(string directory) : IMonitoringTargets
{
    public const string FilePrefix = "launcher-";

    public Task<IReadOnlySet<string>> ListAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlySet<string> ids = Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, FilePrefix + "*.yml")
                .Select(f => Path.GetFileNameWithoutExtension(f)[FilePrefix.Length..])
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>();
        return Task.FromResult(ids);
    }

    public async Task RegisterAsync(AppDefinition app, CancellationToken cancellationToken = default)
    {
        var metrics = app.Metrics ?? throw new InvalidOperationException($"{app.Id} declares no metrics target");
        Directory.CreateDirectory(directory);

        var content = string.Create(CultureInfo.InvariantCulture, $"""
            # Managed by App Launcher while the Monitoring switch of {app.DisplayName} is on. Do not edit.
            - targets: ["{metrics.Address}"]
              labels:
                job: {metrics.Job}
                app: {metrics.App}

            """).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Write then rename, so Prometheus never reads a half-written file.
        var path = PathFor(app.Id);
        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, content, cancellationToken).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    public Task UnregisterAsync(string appId, CancellationToken cancellationToken = default)
    {
        File.Delete(PathFor(appId)); // does nothing when the file is already gone
        return Task.CompletedTask;
    }

    private string PathFor(string appId) => Path.Combine(directory, $"{FilePrefix}{appId}.yml");
}
