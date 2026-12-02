using AppLauncher.Core.Reconciler;
using AppLauncher.Core.Tests.Support;
using Rec = AppLauncher.Core.Reconciler.Reconciler;

namespace AppLauncher.Core.Tests;

public class ReconcilerTests
{
    private static readonly AppLauncher.Core.Catalog.AppCatalog Catalog = FakeWorld.DefaultCatalog;
    private static readonly string[] AppIds = ["invoices", "offers"];

    private static Rec Create(FakeWorld world) => new(Catalog, world, world, world);

    private static DesiredState Want(bool invRun, bool invMon, bool offRun, bool offMon) =>
        DesiredState.AllOff.With("invoices", new AppSwitches(invRun, invMon)).With("offers", new AppSwitches(offRun, offMon));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void AssertMatches(FakeWorld world, DesiredState desired)
    {
        var needsDocker = desired.NeedsDocker(Catalog);
        Assert.Equal(needsDocker, world.DockerAvailable);
        if (!needsDocker)
        {
            return;
        }

        foreach (var id in AppIds)
        {
            var switches = desired.For(id);
            Assert.Equal(switches.Running, world.AppRunning(id));
            Assert.Equal(switches.Running, world.AnyAppServiceRunning(id));
            if (Catalog.Find(id)!.MonitoringServices.Any())
            {
                Assert.Equal(switches.Monitoring, world.MonitoringRunning(id));
            }
        }

        Assert.Equal(desired.NeedsHub(Catalog), world.HubRunning());
        Assert.Equal(desired.NeedsHub(Catalog), world.HubAnyRunning());
    }

    public static TheoryData<int, int> AllSwitchCombinationsFromEveryStart()
    {
        var data = new TheoryData<int, int>();
        for (var start = 0; start < 4; start++)
        {
            for (var combo = 0; combo < 16; combo++)
            {
                data.Add(start, combo);
            }
        }

        return data;
    }

    private static FakeWorld WorldFor(int start)
    {
        var world = new FakeWorld(Catalog);
        switch (start)
        {
            case 0: // everything off, Docker down
                break;
            case 1: // Docker up, everything stopped
                world.DockerAvailable = true;
                break;
            case 2: // everything running
                world.DockerAvailable = true;
                world.RunApp("invoices");
                world.RunApp("offers", monitoring: true);
                world.RunHub();
                break;
            default: // mixed: invoices and the hub running, one offers service up, offers restarts with Docker
                world.DockerAvailable = true;
                world.RunApp("invoices");
                world.RunHub();
                world.Set("off", "bot", AppLauncher.Core.Docker.ContainerStatus.Running);
                break;
        }

        return world;
    }

    [Theory]
    [MemberData(nameof(AllSwitchCombinationsFromEveryStart))]
    public async Task Reconcile_ReachesEveryCombinationFromEveryStart(int start, int combo)
    {
        var world = WorldFor(start);
        world.RestartsWithDocker("off", "agent");
        var desired = Want((combo & 1) != 0, (combo & 2) != 0, (combo & 4) != 0, (combo & 8) != 0);

        var result = await Create(world).ReconcileAsync(desired, null, Ct);

        Assert.True(result.Succeeded, string.Join("; ", result.Failures.Select(f => f.Message)));
        AssertMatches(world, desired);
    }

    [Fact]
    public async Task Reconcile_StopsContainersThatDockerBroughtBack()
    {
        var world = new FakeWorld(Catalog);
        world.RestartsWithDocker("off", "agent");
        var desired = Want(true, false, false, false);

        var result = await Create(world).ReconcileAsync(desired, null, Ct);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Passes);
        Assert.Equal(["start-docker", "start:invoices:app", "stop:offers:agent"], world.Log);
    }

    [Fact]
    public async Task Reconcile_WhenAlreadyConverged_DoesNothing()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        world.RunApp("invoices");

        var result = await Create(world).ReconcileAsync(Want(true, false, false, false), null, Ct);

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.Passes);
        Assert.Empty(world.Log);
    }

    [Fact]
    public async Task Reconcile_StopsDockerLast()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        world.RunApp("invoices");
        world.RunApp("offers", monitoring: true);
        world.RunHub();

        var result = await Create(world).ReconcileAsync(DesiredState.AllOff, null, Ct);

        Assert.True(result.Succeeded);
        Assert.Equal("stop-docker", world.Log[^1]);
        Assert.Equal(3, world.Log.Count(l => l.StartsWith("stop:", StringComparison.Ordinal)));
        Assert.False(world.DockerAvailable);
    }

    [Fact]
    public async Task Reconcile_ReportsProgressPerStep()
    {
        var world = new FakeWorld(Catalog);
        var progress = new ProgressLog();

        await Create(world).ReconcileAsync(Want(true, false, false, false), progress, Ct);

        var first = progress.Items.Where(p => p.Pass == 1).ToList();
        Assert.Equal(["Started", "Succeeded", "Started", "Succeeded"], first.Select(p => p.State.ToString()));
        Assert.Equal(["start-docker", "start-docker", "start:invoices:app", "start:invoices:app"], first.Select(p => p.Step.Key));
        Assert.All(first, p => Assert.Equal(2, p.StepCount));
    }

    [Fact]
    public async Task Reconcile_DockerStartFailure_AbortsEverything()
    {
        var world = new FakeWorld(Catalog) { FailNext = "Docker Desktop is not installed" };

        var result = await Create(world).ReconcileAsync(Want(true, false, false, false), null, Ct);

        Assert.False(result.Succeeded);
        Assert.False(result.Converged);
        Assert.Equal(["start-docker"], world.Log);
        Assert.Contains("not installed", Assert.Single(result.Failures).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconcile_FailedStop_PreventsStoppingDocker()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        world.RunApp("invoices");
        world.FailWhen = key => key == "stop:invoices:app";

        var result = await Create(world).ReconcileAsync(DesiredState.AllOff, null, Ct);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("stop-docker", world.Log);
        Assert.True(world.DockerAvailable);
        Assert.Equal(Rec.MaxPasses, result.Passes);
        Assert.Equal("stop:invoices:app", Assert.Single(result.Failures).Step.Key);
    }

    [Fact]
    public async Task Reconcile_TransientFailure_IsRetriedOnNextPass()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        var calls = 0;
        world.FailWhen = key => key == "start:invoices:app" && ++calls == 1;

        var result = await Create(world).ReconcileAsync(Want(true, false, false, false), null, Ct);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Passes);
        Assert.True(world.AppRunning("invoices"));
    }

    [Fact]
    public async Task Reconcile_OneFailingStep_DoesNotBlockTheOthers()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        world.FailWhen = key => key.StartsWith("start:invoices", StringComparison.Ordinal);

        var result = await Create(world).ReconcileAsync(Want(true, false, true, false), null, Ct);

        Assert.False(result.Succeeded);
        Assert.True(world.AppRunning("offers"));
        Assert.False(world.AppRunning("invoices"));
    }

    [Fact]
    public async Task Reconcile_NotDeployedApp_IsReportedAsNoteAndStillConverges()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        world.Remove("inv", "app");

        var result = await Create(world).ReconcileAsync(Want(true, false, false, false), null, Ct);

        Assert.True(result.Succeeded);
        Assert.Contains(result.Notes, n => n.Contains("no container", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reconcile_ForeignContainer_KeepsDockerRunning()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        world.RunApp("invoices");
        world.AddForeignContainer();

        var result = await Create(world).ReconcileAsync(DesiredState.AllOff, null, Ct);

        Assert.True(result.Succeeded);
        Assert.True(world.DockerAvailable);
        Assert.False(world.AppRunning("invoices"));
        Assert.Contains(result.Notes, n => n.Contains("Docker stays on", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reconcile_Cancelled_Throws_AndLeavesNothingHalfDone()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true };
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Create(world).ReconcileAsync(Want(true, false, false, false), null, cts.Token));

        Assert.False(world.AppRunning("invoices"));
    }
}
