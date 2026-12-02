using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Reconciler;

/// <summary>
/// Serializes reconcile runs and coalesces rapid requests: while a run is in progress only the
/// latest requested state is kept, so flipping a switch five times starts one follow-up run, not five.
/// Every caller gets the result of the first run that started after its request.
/// </summary>
public sealed class ReconcilerService(Reconciler reconciler, IProgress<ReconcileProgress>? progress = null) : IDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _shutdown = new();
    private DesiredState? _pending;
    private List<TaskCompletionSource<ReconcileResult>> _waiters = [];
    private bool _workerRunning;

    /// <summary>Requests the state and completes when a run that started after this call has finished.</summary>
    public Task<ReconcileResult> ApplyAsync(DesiredState desired, AppCatalog catalog, CancellationToken cancellationToken = default)
    {
        var unknown = desired.Switches.Keys.Where(id => catalog.Find(id) is null).ToList();
        if (unknown.Count > 0)
        {
            throw new ArgumentException($"Unknown app id(s): {string.Join(", ", unknown)}", nameof(desired));
        }

        var waiter = new TaskCompletionSource<ReconcileResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _pending = desired;
            _waiters.Add(waiter);
            if (!_workerRunning)
            {
                _workerRunning = true;
                _ = Task.Run(WorkerAsync, CancellationToken.None);
            }
        }

        return waiter.Task.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private async Task WorkerAsync()
    {
        while (true)
        {
            DesiredState desired;
            List<TaskCompletionSource<ReconcileResult>> waiters;
            lock (_gate)
            {
                if (_pending is null)
                {
                    _workerRunning = false;
                    return;
                }

                desired = _pending;
                _pending = null;
                waiters = _waiters;
                _waiters = [];
            }

            try
            {
                var result = await reconciler.ReconcileAsync(desired, progress, _shutdown.Token).ConfigureAwait(false);
                waiters.ForEach(w => w.TrySetResult(result));
            }
            catch (OperationCanceledException)
            {
                waiters.ForEach(w => w.TrySetCanceled());
            }
            catch (Exception ex)
            {
                waiters.ForEach(w => w.TrySetException(ex));
            }
        }
    }
}
