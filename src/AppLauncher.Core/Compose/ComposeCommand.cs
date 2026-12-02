using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Compose;

public enum ComposeVerb
{
    Start,
    Stop,
}

/// <summary>A fully described <c>docker compose</c> invocation.</summary>
public sealed record ComposeCommand(
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment);

public static class ComposeCommandBuilder
{
    /// <summary>
    /// Builds <c>docker compose -p PROJECT -f FILE [--env-file HOME/.env] start|stop [services]</c>.
    /// The production folder reaches compose through its environment variable; the contents of
    /// <c>.env</c> are never read by the launcher.
    /// </summary>
    public static ComposeCommand Build(AppDefinition app, ComposeVerb verb, IReadOnlyCollection<string>? services = null)
    {
        var args = new List<string> { "compose", "-p", app.ComposeProject, "-f", Path.Combine(app.RepoPath, app.ComposeFile) };

        if (app.PassEnvFile && app.HomePath is not null)
        {
            args.Add("--env-file");
            args.Add(Path.Combine(app.HomePath, ".env"));
        }

        args.Add(verb == ComposeVerb.Start ? "start" : "stop");

        if (services is not null)
        {
            args.AddRange(services);
        }

        var environment = new Dictionary<string, string>();
        if (app.HomeVariable is not null && app.HomePath is not null)
        {
            environment[app.HomeVariable] = app.HomePath;
        }

        return new ComposeCommand(args, app.RepoPath, environment);
    }
}
