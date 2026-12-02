using System.Reflection;

namespace AppLauncher.Core;

/// <summary>Static facts about the application itself (name, version).</summary>
public static class AppInfo
{
    public const string Name = "AppLauncher";

    /// <summary>Informational version (the git SHA is appended by CI), or "dev" when unknown.</summary>
    public static string Version { get; } = Clean(
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The SDK appends "+&lt;commit hash&gt;" to the informational version; CI already passes the short SHA, so the suffix only repeats it.</summary>
    public static string Clean(string? informationalVersion)
    {
        var plus = informationalVersion?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        var version = plus >= 0 ? informationalVersion![..plus] : informationalVersion;
        return string.IsNullOrWhiteSpace(version) ? "dev" : version;
    }
}
