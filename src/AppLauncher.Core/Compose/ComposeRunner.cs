using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Compose;

/// <summary><see cref="IComposeRunner"/> on top of the <c>docker</c> CLI.</summary>
public sealed class ComposeRunner(IProcessRunner processes) : IComposeRunner
{
    private const string Docker = "docker";

    public Task StartAsync(AppDefinition app, IReadOnlyCollection<string>? services = null, CancellationToken cancellationToken = default) =>
        RunAsync(app, ComposeVerb.Start, services, cancellationToken);

    public Task StopAsync(AppDefinition app, IReadOnlyCollection<string>? services = null, CancellationToken cancellationToken = default) =>
        RunAsync(app, ComposeVerb.Stop, services, cancellationToken);

    private async Task RunAsync(AppDefinition app, ComposeVerb verb, IReadOnlyCollection<string>? services, CancellationToken cancellationToken)
    {
        var command = ComposeCommandBuilder.Build(app, verb, services);
        var result = await processes
            .RunAsync(Docker, command.Arguments, command.WorkingDirectory, command.Environment, cancellationToken)
            .ConfigureAwait(false);

        if (!result.Succeeded)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            throw new ComposeException($"docker compose {verb.ToString().ToLowerInvariant()} failed for '{app.Id}' (exit {result.ExitCode}): {detail.Trim()}");
        }
    }
}
