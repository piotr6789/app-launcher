using AppLauncher.Core.Reconciler;
using AppLauncher.Core.Tests.Support;
using Rec = AppLauncher.Core.Reconciler.Reconciler;

namespace AppLauncher.Core.Tests;

public class ReconcilerServiceTests
{
    private static readonly AppLauncher.Core.Catalog.AppCatalog Catalog = FakeWorld.DefaultCatalog;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DesiredState Inv(bool running) => DesiredState.AllOff.With("invoices", new AppSwitches(running, false));

    private static ReconcilerService Service(FakeWorld world) => new(new Rec(Catalog, world, world, world));

    [Fact]
    public async Task Apply_RunsAndReturnsTheResult()
    {
        var world = new FakeWorld(Catalog);
        using var service = Service(world);

        var result = await service.ApplyAsync(Inv(true), Catalog, Ct);

        Assert.True(result.Succeeded);
        Assert.True(world.AppRunning("invoices"));
    }

    [Fact]
    public async Task Apply_RapidChangesWhileRunning_AreCoalescedIntoOneFollowUpRun()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.OnStep = async key =>
        {
            if (key == "start:invoices:app")
            {
                entered.TrySetResult();
                await release.Task;
            }
        };
        using var service = Service(world);

        var first = service.ApplyAsync(Inv(true), Catalog, Ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        // while the first run is blocked: on, off, on, off, finally on again
        var queued = new[]
        {
            service.ApplyAsync(Inv(false), Catalog, Ct),
            service.ApplyAsync(Inv(true), Catalog, Ct),
            service.ApplyAsync(Inv(false), Catalog, Ct),
            service.ApplyAsync(DesiredState.AllOff.With("offers", new AppSwitches(true, false)), Catalog, Ct),
        };
        release.SetResult();

        await first;
        var results = await Task.WhenAll(queued);

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Same(results[0], results[3]); // one shared follow-up run, only the last state mattered
        Assert.False(world.AppRunning("invoices"));
        Assert.True(world.AppRunning("offers"));
        Assert.Equal(1, world.Log.Count(l => l == "start:offers:agent,bot"));
        Assert.Equal(1, world.Log.Count(l => l == "start:invoices:app")); // never restarted by the intermediate states
    }

    [Fact]
    public async Task Apply_NeverRunsTwoReconcilesAtOnce()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        var active = 0;
        var peak = 0;
        world.OnStep = async _ =>
        {
            peak = Math.Max(peak, Interlocked.Increment(ref active));
            await Task.Delay(20, Ct);
            Interlocked.Decrement(ref active);
        };
        using var service = Service(world);

        var tasks = Enumerable.Range(0, 6).Select(i => service.ApplyAsync(Inv(i % 2 == 1), Catalog, Ct)).ToList();
        await Task.WhenAll(tasks);

        Assert.Equal(1, peak);
    }

    [Fact]
    public async Task Apply_UnknownApp_Throws()
    {
        using var service = Service(new FakeWorld(Catalog));
        var bad = DesiredState.AllOff.With("nope", new AppSwitches(true, false));

        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(bad, Catalog, Ct));
    }

    [Fact]
    public async Task Apply_FailingStep_ReportsFailure_AndTheServiceKeepsWorking()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        var boom = true;
        world.OnStep = _ => boom ? throw new InvalidOperationException("engine exploded") : Task.CompletedTask;
        using var service = Service(world);

        var failed = await service.ApplyAsync(Inv(true), Catalog, Ct);
        Assert.False(failed.Succeeded);

        boom = false;
        var recovered = await service.ApplyAsync(Inv(true), Catalog, Ct);
        Assert.True(recovered.Succeeded);
        Assert.True(world.AppRunning("invoices"));
    }

    [Fact]
    public async Task Apply_CallerCancellation_DoesNotStopTheRun()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.OnStep = _ => release.Task;
        using var service = Service(world);
        using var cts = new CancellationTokenSource();

        var waiting = service.ApplyAsync(Inv(true), Catalog, cts.Token);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        release.SetResult();
        var next = await service.ApplyAsync(Inv(true), Catalog, Ct);

        Assert.True(next.Succeeded);
        Assert.True(world.AppRunning("invoices"));
    }

    [Fact]
    public async Task Apply_EngineBreaksMidRun_FaultsEveryWaiter_AndTheServiceRecovers()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true, ListThrows = true };
        using var service = Service(world);

        var first = service.ApplyAsync(Inv(true), Catalog, Ct);
        await Assert.ThrowsAsync<IOException>(() => first);

        world.ListThrows = false;
        var recovered = await service.ApplyAsync(Inv(true), Catalog, Ct);

        Assert.True(recovered.Succeeded);
    }
}
