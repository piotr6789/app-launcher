namespace AppLauncher.App;

/// <summary>
/// Only one launcher may run (two would fight over Docker). A second start does not just exit: it asks
/// the running one to show its window, so a click on the desktop shortcut always shows something.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private readonly bool _isFirst;

    public SingleInstance(string name)
    {
        // Not owned: being the process that created the named mutex (and keeps its handle) is enough, and
        // nothing has to be released from a particular thread.
        _mutex = new Mutex(initiallyOwned: false, $@"Local\{name}", out _isFirst);
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Show");
    }

    public bool IsFirst => _isFirst;

    /// <summary>Tells the running instance to show its window.</summary>
    public void SignalExisting() => _show.Set();

    /// <summary>Calls <paramref name="onShow"/> (on a background thread) whenever a second start asks for the window.</summary>
    public void Listen(Action onShow, CancellationToken cancellationToken)
    {
        _ = Task.Run(
            () =>
            {
                var handles = new[] { _show, cancellationToken.WaitHandle };
                while (WaitHandle.WaitAny(handles) == 0)
                {
                    onShow();
                }
            },
            CancellationToken.None);
    }

    public void Dispose()
    {
        _mutex.Dispose();
        _show.Dispose();
    }
}
