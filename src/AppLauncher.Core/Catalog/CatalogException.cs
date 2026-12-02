namespace AppLauncher.Core.Catalog;

/// <summary>The catalog file is malformed or inconsistent. <see cref="Problems"/> lists everything wrong.</summary>
public sealed class CatalogException : Exception
{
    public CatalogException(IReadOnlyList<string> problems)
        : base("Invalid app catalog: " + string.Join("; ", problems))
    {
        Problems = problems;
    }

    public IReadOnlyList<string> Problems { get; }
}
