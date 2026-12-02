using System.Text.Json;
using System.Text.Json.Serialization;

namespace AppLauncher.Core.Catalog;

/// <summary>Parses and validates the JSON app catalog.</summary>
public static class CatalogLoader
{
    /// <summary>Placeholder expanded to the projects folder (e.g. <c>C:\projekty</c>) in every path.</summary>
    public const string RootToken = "{root}";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed record CatalogFile(List<AppDefinition>? Apps, AppDefinition? Hub);

    public static AppCatalog Load(string path, string root) => Parse(File.ReadAllText(path), root);

    public static AppCatalog Parse(string json, string root)
    {
        CatalogFile? file;
        try
        {
            file = JsonSerializer.Deserialize<CatalogFile>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new CatalogException([$"JSON error: {ex.Message}"]);
        }

        var problems = new List<string>();
        if (file?.Hub is null)
        {
            problems.Add("'hub' is missing");
        }

        if (file?.Apps is null or { Count: 0 })
        {
            problems.Add("'apps' is missing or empty");
        }

        if (problems.Count > 0)
        {
            throw new CatalogException(problems);
        }

        var apps = file!.Apps!.Select(a => ExpandPaths(a, root)).ToList();
        var hub = ExpandPaths(file.Hub!, root);

        problems.AddRange(Validate(apps, hub));
        if (problems.Count > 0)
        {
            throw new CatalogException(problems);
        }

        return new AppCatalog(apps, hub);
    }

    private static bool IsLocalHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.Host is "localhost" or "127.0.0.1";

    private static AppDefinition ExpandPaths(AppDefinition app, string root) => app with
    {
        RepoPath = Expand(app.RepoPath, root),
        HomePath = app.HomePath is null ? null : Expand(app.HomePath, root),
        TargetsPath = app.TargetsPath is null ? null : Expand(app.TargetsPath, root),
    };

    private static bool IsLabel(string value) =>
        value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool IsAddress(string value)
    {
        var parts = value.Split(':');
        return parts.Length == 2
            && parts[0].Length > 0
            && parts[0].All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-')
            && int.TryParse(parts[1], out var port)
            && port is > 0 and < 65536;
    }

    private static string Expand(string value, string root) =>
        value.Replace(RootToken, root.TrimEnd('\\', '/'), StringComparison.Ordinal);

    private static IEnumerable<string> Validate(IReadOnlyList<AppDefinition> apps, AppDefinition hub)
    {
        var all = apps.Append(hub).ToList();

        foreach (var duplicate in all.GroupBy(a => a.Id).Where(g => g.Count() > 1))
        {
            yield return $"duplicate app id '{duplicate.Key}'";
        }

        foreach (var duplicate in all.GroupBy(a => a.ComposeProject).Where(g => g.Count() > 1))
        {
            yield return $"compose project '{duplicate.Key}' is used by more than one app";
        }

        foreach (var app in all)
        {
            var name = string.IsNullOrWhiteSpace(app.Id) ? "(no id)" : app.Id;

            if (string.IsNullOrWhiteSpace(app.Id) || app.Id.Any(c => !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')))
            {
                yield return $"{name}: id must be lowercase letters, digits and '-'";
            }

            if (string.IsNullOrWhiteSpace(app.DisplayName))
            {
                yield return $"{name}: displayName is empty";
            }

            if (app.Services is null or { Count: 0 })
            {
                yield return $"{name}: no services declared";
                continue;
            }

            if (app.Services.GroupBy(s => s.Name).Any(g => g.Count() > 1))
            {
                yield return $"{name}: duplicate service names";
            }

            if (!app.AppServices.Any())
            {
                yield return $"{name}: needs at least one service with role 'app'";
            }

            if (app.HomeVariable is null != app.HomePath is null)
            {
                yield return $"{name}: homeVariable and homePath must be set together";
            }

            if (app.Url is not null && !IsLocalHttpUrl(app.Url))
            {
                yield return $"{name}: url must be an http(s) address on localhost or 127.0.0.1";
            }

            if (app.PassEnvFile && app.HomePath is null)
            {
                yield return $"{name}: passEnvFile requires homePath";
            }
        }

        foreach (var app in apps.Where(a => a.Metrics is not null))
        {
            var m = app.Metrics!;
            if (!IsAddress(m.Address ?? string.Empty))
            {
                yield return $"{app.Id}: metrics.address must look like host:port (lowercase, e.g. myapp:8000)";
            }

            if (!IsLabel(m.Job ?? string.Empty) || !IsLabel(m.App ?? string.Empty))
            {
                yield return $"{app.Id}: metrics.job and metrics.app are required (letters, digits, - and _)";
            }
        }

        if (apps.Any(a => a.Metrics is not null) && string.IsNullOrWhiteSpace(hub.TargetsPath))
        {
            yield return $"{hub.Id}: targetsPath is required when an app declares metrics";
        }

        if (apps.Any(a => a.Metrics is null && a.MonitoringServices.Any()))
        {
            yield return "an app with monitoring-only services must declare metrics, otherwise nothing scrapes them";
        }

        if (hub.MonitoringServices.Any())
        {
            yield return $"{hub.Id}: the hub has no monitoring-only services";
        }
    }
}
