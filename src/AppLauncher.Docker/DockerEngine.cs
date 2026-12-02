using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AppLauncher.Core.Docker;
using Docker.DotNet;
using Docker.DotNet.Models;

namespace AppLauncher.Docker;

/// <summary><see cref="IDockerEngine"/> over the local Docker Engine API (named pipe on Windows).</summary>
public sealed class DockerEngine : IDockerEngine, IDisposable
{
    private readonly DockerClient _client;

    public DockerEngine()
        : this(new DockerClientBuilder().Build())
    {
    }

    internal DockerEngine(DockerClient client)
    {
        _client = client;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            await _client.System.PingAsync(timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Pipe missing, engine starting or timeout: all mean "not available (yet)".
            return false;
        }
    }

    public async Task<IReadOnlyList<ContainerInfo>> ListContainersAsync(string? composeProject = null, CancellationToken cancellationToken = default)
    {
        var parameters = new ContainersListParameters { All = true };
        if (composeProject is not null)
        {
            parameters.Filters = new Dictionary<string, IDictionary<string, bool>>
            {
                ["label"] = new Dictionary<string, bool> { [$"{ContainerMapping.ProjectLabel}={composeProject}"] = true },
            };
        }

        var containers = await _client.Containers.ListContainersAsync(parameters, cancellationToken).ConfigureAwait(false);

        return containers
            .Where(c => !(c.Labels?.TryGetValue(ContainerMapping.OneOffLabel, out var oneOff) == true
                && string.Equals(oneOff, "True", StringComparison.OrdinalIgnoreCase)))
            .Select(c => new ContainerInfo(
                c.ID,
                c.Names?.FirstOrDefault()?.TrimStart('/') ?? c.ID,
                Lookup(c.Labels, ContainerMapping.ProjectLabel),
                Lookup(c.Labels, ContainerMapping.ServiceLabel),
                ContainerMapping.ParseStatus(c.State),
                ContainerMapping.ParseHealth(c.Status)))
            .ToList();
    }

    public async IAsyncEnumerable<ContainerEvent> WatchEventsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateUnbounded<ContainerEvent>(new UnboundedChannelOptions { SingleReader = true });
        var parameters = new ContainerEventsParameters
        {
            Filters = new Dictionary<string, IDictionary<string, bool>>
            {
                ["type"] = new Dictionary<string, bool> { ["container"] = true },
            },
        };

        var pump = Task.Run(
            async () =>
            {
                try
                {
                    await _client.System.MonitorEventsAsync(
                        parameters,
                        new Progress<Message>(m => channel.Writer.TryWrite(ToEvent(m))),
                        cancellationToken).ConfigureAwait(false);
                    channel.Writer.TryComplete();
                }
                catch (Exception ex)
                {
                    channel.Writer.TryComplete(ex);
                }
            },
            CancellationToken.None);

        try
        {
            await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return item;
            }
        }
        finally
        {
            await pump.ConfigureAwait(false);
        }
    }

    public void Dispose() => _client.Dispose();

    private static string? Lookup(IDictionary<string, string>? map, string key) =>
        map is not null && map.TryGetValue(key, out var value) ? value : null;

    private static ContainerEvent ToEvent(Message message)
    {
        var attributes = message.Actor?.Attributes;
        return new ContainerEvent(
            message.Action ?? string.Empty,
            message.Actor?.ID ?? string.Empty,
            Lookup(attributes, ContainerMapping.ProjectLabel),
            Lookup(attributes, ContainerMapping.ServiceLabel),
            DateTimeOffset.FromUnixTimeSeconds(message.Time ?? 0));
    }
}
