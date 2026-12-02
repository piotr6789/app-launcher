namespace AppLauncher.Presentation;

/// <summary>Marshals work onto the UI thread. The Avalonia app implements it; tests run inline.</summary>
public interface IUiDispatcher
{
    /// <summary>Runs the action on the UI thread, inline when already there.</summary>
    Task InvokeAsync(Action action);

    /// <summary>Queues the action on the UI thread without waiting.</summary>
    void Post(Action action);
}

/// <summary>Runs everything immediately on the calling thread. For tests and headless use.</summary>
public sealed class ImmediateDispatcher : IUiDispatcher
{
    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    public void Post(Action action) => action();
}
