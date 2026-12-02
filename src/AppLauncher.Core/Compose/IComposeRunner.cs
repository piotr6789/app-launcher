using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Compose;

public sealed class ComposeException : Exception
{
    public ComposeException(string message)
        : base(message)
    {
    }
}

/// <summary>Starts and stops the existing containers of an app (never builds or recreates them).</summary>
public interface IComposeRunner
{
    /// <summary>Starts the given services, or all services of the app when <paramref name="services"/> is null.</summary>
    Task StartAsync(AppDefinition app, IReadOnlyCollection<string>? services = null, CancellationToken cancellationToken = default);

    Task StopAsync(AppDefinition app, IReadOnlyCollection<string>? services = null, CancellationToken cancellationToken = default);
}
