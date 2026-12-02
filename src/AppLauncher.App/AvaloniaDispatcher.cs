using AppLauncher.Presentation;
using Avalonia.Threading;

namespace AppLauncher.App;

/// <summary>Runs view-model work on Avalonia's UI thread.</summary>
public sealed class AvaloniaDispatcher : IUiDispatcher
{
    public Task InvokeAsync(Action action) =>
        Dispatcher.UIThread.CheckAccess() ? RunInline(action) : Dispatcher.UIThread.InvokeAsync(action).GetTask();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    private static Task RunInline(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
