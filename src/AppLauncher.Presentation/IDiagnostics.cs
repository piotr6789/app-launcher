namespace AppLauncher.Presentation;

/// <summary>Where the view models write what happened, so a problem can be understood after the fact.</summary>
public interface IDiagnostics
{
    void LogInfo(string message);

    void LogError(string message);
}

/// <summary>Discards everything; the default when no log is wanted (tests).</summary>
public sealed class NullDiagnostics : IDiagnostics
{
    public void LogInfo(string message)
    {
    }

    public void LogError(string message)
    {
    }
}
