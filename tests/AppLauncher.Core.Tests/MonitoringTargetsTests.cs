using AppLauncher.Core.Docker;
using AppLauncher.Core.Monitoring;
using AppLauncher.Core.Reconciler;
using AppLauncher.Core.Tests.Support;
using Rec = AppLauncher.Core.Reconciler.Reconciler;

namespace AppLauncher.Core.Tests;

public sealed class MonitoringTargetsTests : IDisposable
{
    private static readonly AppLauncher.Core.Catalog.AppCatalog Catalog = FakeWorld.DefaultCatalog;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "applauncher-targets-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static DesiredState Want(bool invMon = false, bool offMon = false, bool invRun = false) =>
        DesiredState.AllOff.With("invoices", new AppSwitches(invRun, invMon)).With("offers", new AppSwitches(false, offMon));

    private static ObservedState Observed(bool docker, params string[] registered) =>
        new(docker, [], registered.ToHashSet());

    private static string[] Keys(ReconcilePlan plan) => [.. plan.Steps.Select(s => s.Key)];

    // ---- planner

    [Fact]
    public void MonitoringOn_RegistersTheTargetBeforeDockerAndHubStart()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(offMon: true), Observed(docker: false));

        Assert.Equal(["targets:+offers", "start-docker", "start:hub:prometheus,grafana", "start:offers:metrics"], Keys(plan));
    }

    [Fact]
    public void MonitoringOff_RemovesTheTarget_WithoutNeedingDocker()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(), Observed(docker: false, "offers"));

        Assert.Equal(["targets:-offers"], Keys(plan));
    }

    [Fact]
    public void ARegisteredTargetOfAnAppThatIsStillMonitored_IsLeftAlone()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(invMon: true), new ObservedState(true, [], new HashSet<string> { "invoices" }));

        Assert.DoesNotContain(plan.Steps, s => s is SyncTargetsStep);
    }

    [Fact]
    public void WithoutManagedTargets_NoTargetStepIsPlanned()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(invMon: true), new ObservedState(false, []));

        Assert.DoesNotContain(plan.Steps, s => s is SyncTargetsStep);
    }

    [Fact]
    public void RunningWithoutMonitoring_RegistersNothing()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(invRun: true), Observed(docker: false));

        Assert.Equal(["start-docker", "start:invoices:app"], Keys(plan));
    }

    [Fact]
    public void SwappingMonitoringBetweenApps_RegistersOneAndRemovesTheOther()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(offMon: true), Observed(docker: false, "invoices"));

        Assert.Equal("targets:+offers-invoices", Keys(plan)[0]);
    }

    // ---- state at startup

    private static ContainerInfo Up(string project, string service) =>
        new($"{project}-{service}", $"{project}-{service}-1", project, service, ContainerStatus.Running, ContainerHealth.None);

    [Fact]
    public void AtStartup_AnAppWithoutASidecar_IsMonitored_WhenTheHubRunsAndItsTargetIsRegistered()
    {
        var observed = new ObservedState(true, [Up("inv", "app"), Up("mon", "prometheus")], new HashSet<string> { "invoices" });

        var desired = DesiredState.FromObserved(Catalog, observed);

        Assert.Equal(new AppSwitches(true, true), desired.For("invoices"));
        Assert.Equal(new AppSwitches(false, false), desired.For("offers"));
    }

    [Fact]
    public void AtStartup_AStaleTargetWithTheHubDown_DoesNotCountAsMonitoring()
    {
        var observed = new ObservedState(false, [], new HashSet<string> { "invoices" });

        var desired = DesiredState.FromObserved(Catalog, observed);

        Assert.Equal(AppSwitches.Off, desired.For("invoices"));
    }

    [Fact]
    public void AtStartup_RunningSidecars_StillMeanMonitoring_WithoutAnyTargetFile()
    {
        var observed = new ObservedState(true, [Up("off", "agent"), Up("off", "bot"), Up("off", "metrics")], new HashSet<string>());

        Assert.True(DesiredState.FromObserved(Catalog, observed).For("offers").Monitoring);
    }

    // ---- reconciler end to end

    [Fact]
    public async Task SwitchingMonitoringOnAndOff_RegistersAndRemovesTheTarget_AndStopsDockerAtTheEnd()
    {
        var world = new FakeWorld(Catalog);
        var reconciler = new Rec(Catalog, world, world, world, world);

        var on = await reconciler.ReconcileAsync(Want(offMon: true), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(on.Succeeded);
        Assert.Contains("offers", world.Targets);
        Assert.Equal("register:offers", world.Log[0]); // before Docker is started

        var off = await reconciler.ReconcileAsync(Want(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(off.Succeeded);
        Assert.Empty(world.Targets);
        Assert.False(world.DockerAvailable);
    }

    [Fact]
    public async Task AFailedTargetWrite_IsReported_ButDoesNotKeepOtherSteps_FromRunning()
    {
        var world = new FakeWorld(Catalog) { FailWhen = key => key.StartsWith("register:", StringComparison.Ordinal) };
        var reconciler = new Rec(Catalog, world, world, world, world);

        var result = await reconciler.ReconcileAsync(Want(offMon: true), cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures, f => f.Step is SyncTargetsStep);
        Assert.True(world.MonitoringRunning("offers")); // the containers still came up
    }

    [Fact]
    public async Task AFailedTargetCleanup_DoesNotBlockStoppingDocker()
    {
        var world = new FakeWorld(Catalog) { DockerAvailable = true, FailWhen = key => key.StartsWith("unregister:", StringComparison.Ordinal) };
        world.Targets.Add("offers");
        var reconciler = new Rec(Catalog, world, world, world, world);

        await reconciler.ReconcileAsync(Want(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(world.DockerAvailable);
    }

    // ---- file store

    private static AppLauncher.Core.Catalog.AppDefinition Offers => Catalog.Find("offers")!;

    [Fact]
    public async Task Register_WritesAPrometheusFileSdFile_WithNoTempLeftBehind()
    {
        var store = new FileMonitoringTargets(_dir);

        await store.RegisterAsync(Offers, TestContext.Current.CancellationToken);

        var text = await File.ReadAllTextAsync(Path.Combine(_dir, "launcher-offers.yml"), TestContext.Current.CancellationToken);
        Assert.Contains("- targets: [\"off-metrics:9101\"]", text, StringComparison.Ordinal);
        Assert.Contains("    job: off", text, StringComparison.Ordinal);
        Assert.Contains("    app: off", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', text);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task List_ReturnsOnlyLauncherFiles_SoHandWrittenTargetsAreNeverTouched()
    {
        var store = new FileMonitoringTargets(_dir);
        await store.RegisterAsync(Offers, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_dir, "manual.yml"), "- targets: [\"x:1\"]", TestContext.Current.CancellationToken);

        var ids = await store.ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["offers"], ids);
    }

    [Fact]
    public async Task Unregister_RemovesTheFile_AndIsHarmlessWhenItIsAlreadyGone()
    {
        var store = new FileMonitoringTargets(_dir);
        await store.RegisterAsync(Offers, TestContext.Current.CancellationToken);

        await store.UnregisterAsync("offers", TestContext.Current.CancellationToken);
        await store.UnregisterAsync("offers", TestContext.Current.CancellationToken);

        Assert.Empty(await store.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task List_OfAMissingFolder_IsEmpty()
    {
        var store = new FileMonitoringTargets(Path.Combine(_dir, "nope"));

        Assert.Empty(await store.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Register_Twice_OverwritesWithoutError()
    {
        var store = new FileMonitoringTargets(_dir);

        await store.RegisterAsync(Offers, TestContext.Current.CancellationToken);
        await store.RegisterAsync(Offers, TestContext.Current.CancellationToken);

        Assert.Single(Directory.GetFiles(_dir));
    }
}
