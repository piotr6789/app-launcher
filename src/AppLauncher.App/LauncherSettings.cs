using System.Text.Json;
using AppLauncher.Core.Catalog;

namespace AppLauncher.App;

/// <summary>User settings in <c>%LOCALAPPDATA%\AppLauncher\settings.json</c>; every field is optional.</summary>
public sealed record LauncherSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip };

    public const string DefaultProjectsRoot = @"C:\projekty";

    /// <summary>Folder that holds the app repositories and their production folders (the {root} token).</summary>
    public string ProjectsRoot { get; init; } = DefaultProjectsRoot;

    /// <summary>Own catalog instead of the bundled default.</summary>
    public string? CatalogPath { get; init; }

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AppLauncher");

    public static LauncherSettings Load(string? folder = null)
    {
        var path = Path.Combine(folder ?? Folder, "settings.json");
        var loaded = File.Exists(path)
            ? JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), JsonOptions)
            : null;
        var settings = loaded ?? new LauncherSettings();

        var overrideRoot = Environment.GetEnvironmentVariable("APPLAUNCHER_ROOT");
        return string.IsNullOrWhiteSpace(overrideRoot) ? settings : settings with { ProjectsRoot = overrideRoot };
    }

    /// <summary>Picks the catalog: the configured file, else <c>catalog.json</c> in the settings folder, else the bundled default.</summary>
    public AppCatalog LoadCatalog(string? folder = null)
    {
        var settingsFolder = folder ?? Folder;
        var candidates = new[]
        {
            CatalogPath,
            Path.Combine(settingsFolder, "catalog.json"),
            Path.Combine(AppContext.BaseDirectory, "catalog", "apps.default.json"),
        };

        var file = candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && File.Exists(c))
            ?? throw new FileNotFoundException("No app catalog found. Expected catalog\\apps.default.json next to the launcher.");
        return CatalogLoader.Load(file, ProjectsRoot);
    }
}
