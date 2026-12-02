namespace AppLauncher.Core.Catalog;

/// <summary>All controllable apps plus the shared monitoring hub.</summary>
public sealed record AppCatalog(IReadOnlyList<AppDefinition> Apps, AppDefinition Hub)
{
    public AppDefinition? Find(string id) => Apps.FirstOrDefault(a => a.Id == id);
}
