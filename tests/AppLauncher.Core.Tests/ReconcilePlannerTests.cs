using AppLauncher.Core.Docker;
using AppLauncher.Core.Reconciler;
using AppLauncher.Core.Tests.Support;

namespace AppLauncher.Core.Tests;

public class ReconcilePlannerTests
{
    private static readonly AppLauncher.Core.Catalog.AppCatalog Catalog = FakeWorld.DefaultCatalog;

    private static DesiredState Want(bool invRun = false, bool invMon = false, bool offRun = false, bool offMon = false) =>
        DesiredState.AllOff
            .With("invoices", new AppSwitches(invRun, invMon))
            .With("offers", new AppSwitches(offRun, offMon));

    private static ContainerInfo C(string project, string service, ContainerStatus status = ContainerStatus.Running) =>
        new($"{project}-{service}", $"{project}-{service}-1", project, service, status, ContainerHealth.None);

    private static ObservedState Up(params ContainerInfo[] containers) => new(true, containers);

    private static string[] Keys(ReconcilePlan plan) => [.. plan.Steps.Select(s => s.Key)];

    [Fact]
    public void AllOff_DockerDown_NothingToDo()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(), ObservedState.DockerDown);

        Assert.True(plan.IsEmpty);
    }

    [Fact]
    public void FirstAppOn_StartsDockerThenTheApp()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(invRun: true), ObservedState.DockerDown);

        Assert.Equal(["start-docker", "start:invoices:app"], Keys(plan));
    }

    [Fact]
    public void MonitoringOn_StartsDockerHubThenSidecar()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(offMon: true), ObservedState.DockerDown);

        Assert.Equal(["start-docker", "start:hub:prometheus,grafana", "start:offers:metrics"], Keys(plan));
    }

    [Fact]
    public void RunningWithoutMonitoring_DoesNotStartHubOrSidecar()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(offRun: true), ObservedState.DockerDown);

        Assert.Equal(["start-docker", "start:offers:agent,bot"], Keys(plan));
    }

    [Fact]
    public void LastAppOff_StopsItThenDocker()
    {
        var observed = Up(C("inv", "app"));

        var plan = ReconcilePlanner.Plan(Catalog, Want(), observed);

        Assert.Equal(["stop:invoices:app", "stop-docker"], Keys(plan));
    }

    [Fact]
    public void LastMonitoringOff_StopsHubButKeepsDockerWhileAnAppRuns()
    {
        var observed = Up(C("inv", "app"), C("mon", "prometheus"), C("mon", "grafana"), C("off", "metrics"));

        var plan = ReconcilePlanner.Plan(Catalog, Want(invRun: true), observed);

        Assert.Equal(["stop:offers:metrics", "stop:hub:prometheus,grafana"], Keys(plan));
    }

    [Fact]
    public void MonitoringStaysOnForOtherApp_HubKept()
    {
        var observed = Up(C("inv", "app"), C("off", "metrics"), C("mon", "prometheus"), C("mon", "grafana"));

        var plan = ReconcilePlanner.Plan(Catalog, Want(invRun: true, invMon: true), observed);

        // offers monitoring is off now, invoices monitoring is on: hub stays, only the sidecar stops
        Assert.Equal(["stop:offers:metrics"], Keys(plan));
    }

    [Fact]
    public void AlreadyConverged_IsEmpty()
    {
        var observed = Up(C("inv", "app"), C("off", "agent"), C("off", "bot"), C("off", "metrics"), C("mon", "prometheus"), C("mon", "grafana"));

        var plan = ReconcilePlanner.Plan(Catalog, Want(invRun: true, offRun: true, offMon: true), observed);

        Assert.True(plan.IsEmpty);
    }

    [Fact]
    public void OnlyMissingServicesAreStarted()
    {
        var observed = Up(C("off", "agent"), C("off", "bot", ContainerStatus.Exited));

        var plan = ReconcilePlanner.Plan(Catalog, Want(offRun: true), observed);

        Assert.Equal(["start:offers:bot"], Keys(plan));
    }

    [Fact]
    public void NotDeployedService_IsReportedNotStarted()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(invRun: true), Up(C("off", "agent", ContainerStatus.Exited)));

        Assert.True(plan.IsEmpty);
        Assert.Contains(plan.Notes, n => n.Contains("Invoices", StringComparison.Ordinal) && n.Contains("no container", StringComparison.Ordinal));
    }

    [Fact]
    public void ForeignRunningContainer_KeepsDockerAlive()
    {
        var observed = Up(C("inv", "app"), C("someone-elses", "db"));

        var plan = ReconcilePlanner.Plan(Catalog, Want(), observed);

        Assert.Equal(["stop:invoices:app"], Keys(plan));
        Assert.Contains(plan.Notes, n => n.Contains("Docker stays on", StringComparison.Ordinal));
    }

    [Fact]
    public void ForeignStoppedContainer_DoesNotKeepDockerAlive()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(), Up(C("someone-elses", "db", ContainerStatus.Exited)));

        Assert.Equal(["stop-docker"], Keys(plan));
    }

    [Fact]
    public void DockerUpWithNothingRunning_AndNothingWanted_StopsDocker()
    {
        var plan = ReconcilePlanner.Plan(Catalog, Want(), Up());

        Assert.Equal(["stop-docker"], Keys(plan));
    }

    [Fact]
    public void DesiredState_NeedsDockerAndHub()
    {
        Assert.False(Want().NeedsDocker(Catalog));
        Assert.True(Want(invRun: true).NeedsDocker(Catalog));
        Assert.True(Want(offMon: true).NeedsDocker(Catalog));
        Assert.False(Want(invRun: true).NeedsHub(Catalog));
        Assert.True(Want(invMon: true).NeedsHub(Catalog));
    }

    [Fact]
    public void FromObserved_MatchesWhatRuns()
    {
        var observed = Up(C("inv", "app"), C("off", "agent", ContainerStatus.Exited), C("off", "bot", ContainerStatus.Exited), C("off", "metrics"));

        var desired = DesiredState.FromObserved(Catalog, observed);

        Assert.Equal(new AppSwitches(true, false), desired.For("invoices"));
        Assert.Equal(new AppSwitches(false, true), desired.For("offers"));
        Assert.True(ReconcilePlanner.Plan(Catalog, desired, observed).Steps.All(s => s is StartServicesStep { App.Id: "hub" }));
    }

    [Fact]
    public void With_DoesNotMutateOriginal()
    {
        var original = Want();

        var changed = original.With("invoices", new AppSwitches(true, true));

        Assert.False(original.For("invoices").Running);
        Assert.True(changed.For("invoices").Monitoring);
    }
}
