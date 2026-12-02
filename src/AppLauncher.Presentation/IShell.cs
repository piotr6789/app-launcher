namespace AppLauncher.Presentation;

/// <summary>Operating-system actions the view models need, kept behind an interface so tests can observe them.</summary>
public interface IShell
{
    /// <summary>Opens an address in the default browser.</summary>
    void OpenUrl(string url);
}

/// <summary>Does nothing; the default when no shell is supplied.</summary>
public sealed class NullShell : IShell
{
    public void OpenUrl(string url)
    {
    }
}
