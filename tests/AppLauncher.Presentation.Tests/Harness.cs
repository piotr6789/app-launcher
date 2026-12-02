using AppLauncher.Core.Catalog;
using AppLauncher.Core.Reconciler;
using AppLauncher.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;
using Rec = AppLauncher.Core.Reconciler.Reconciler;

namespace AppLauncher.Presentation.Tests;

/// <summary>A main view model on top of the real reconciler and an in-memory Docker.</summary>
internal sealed class Harness : IDisposable
{
    private Harness(FakeWorld world, MainViewModelOptions options, IDiagnostics? diagnostics)
    {
        World = world;
        Time = new FakeTimeProvider();
        Gateway = new ReconcileGateway(world.Catalog, new Rec(world.Catalog, world, world, world, world));
        Vm = new MainViewModel(world.Catalog, world, Gateway, new ImmediateDispatcher(), Time, options, targets: world, diagnostics: diagnostics);
    }

    public FakeWorld World { get; }

    public FakeTimeProvider Time { get; }

    public ReconcileGateway Gateway { get; }

    public MainViewModel Vm { get; }

    public static AppCatalog Catalog => FakeWorld.DefaultCatalog;

    public AppCardViewModel Card(string id) => Vm.Cards.Single(c => c.Id == id);

    /// <summary>Creates the harness, lets the test arrange the world, then does the first observation.</summary>
    public static async Task<Harness> StartAsync(Action<FakeWorld>? arrange = null, MainViewModelOptions? options = null, IDiagnostics? diagnostics = null)
    {
        var world = new FakeWorld(FakeWorld.DefaultCatalog);
        arrange?.Invoke(world);
        var harness = new Harness(world, options ?? new MainViewModelOptions(), diagnostics);
        await harness.Vm.RefreshAsync(TestContext.Current.CancellationToken);
        return harness;
    }

    public void Dispose()
    {
        Vm.Dispose();
        Gateway.Dispose();
    }
}
