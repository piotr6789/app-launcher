using AppLauncher.Core.Catalog;
using AppLauncher.Core.Reconciler;

namespace AppLauncher.Presentation;

/// <summary>What the view models need from the reconciler: apply a state, observe progress.</summary>
public interface IReconcileGateway
{
    event EventHandler<ReconcileProgress>? Progress;

    Task<ReconcileResult> ApplyAsync(DesiredState desired, CancellationToken cancellationToken = default);
}

/// <summary>The real gateway: a coalescing <see cref="ReconcilerService"/> that reports progress as an event.</summary>
public sealed class ReconcileGateway : IReconcileGateway, IProgress<ReconcileProgress>, IDisposable
{
    private readonly AppCatalog _catalog;
    private readonly ReconcilerService _service;

    public ReconcileGateway(AppCatalog catalog, Reconciler reconciler)
    {
        _catalog = catalog;
        _service = new ReconcilerService(reconciler, this);
    }

    public event EventHandler<ReconcileProgress>? Progress;

    public Task<ReconcileResult> ApplyAsync(DesiredState desired, CancellationToken cancellationToken = default) =>
        _service.ApplyAsync(desired, _catalog, cancellationToken);

    void IProgress<ReconcileProgress>.Report(ReconcileProgress value) => Progress?.Invoke(this, value);

    public void Dispose() => _service.Dispose();
}
