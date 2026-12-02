using System.Reflection;

namespace AppLauncher.Core;

/// <summary>Static facts about the application itself (name, version).</summary>
public static class AppInfo
{
    public const string Name = "AppLauncher";

    /// <summary>Informational version (the git SHA is appended by CI), or "dev" when unknown.</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "dev";
}
