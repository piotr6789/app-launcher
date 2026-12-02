using System.ComponentModel;
using AppLauncher.Core.Docker;
using AppLauncher.Core.Tests.Support;

namespace AppLauncher.Presentation.Tests;

public class MainViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BeforeTheFirstObservation_TheViewIsLoading()
    {
        var world = new FakeWorld(FakeWorld.DefaultCatalog);
        var vm = new MainViewModel(world.Catalog, world, new ReconcileGateway(world.Catalog, new AppLauncher.Core.Reconciler.Reconciler(world.Catalog, world, world, world)), new ImmediateDispatcher());

        Assert.True(vm.IsLoading);
        await vm.RefreshAsync(Ct);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task DockerOff_EverythingIsStopped_AndSwitchesAreOff()
    {
        using var h = await Harness.StartAsync();

        Assert.Equal(DockerStatus.Off, h.Vm.DockerStatus);
        Assert.Equal("Docker off", h.Vm.DockerText);
        Assert.Equal("Everything is off \u00B7 Docker is stopped", h.Vm.Summary);
        Assert.All(h.Vm.Cards, c => Assert.False(c.IsRunning || c.IsMonitoring));
        Assert.All(h.Vm.Cards, c => Assert.Equal("Stopped", c.StatusText));
    }

    [Fact]
    public async Task FirstObservation_AdoptsWhatIsAlreadyRunning_WithoutChangingAnything()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
            w.RunApp("offers", monitoring: true);
            w.RunHub();
        });
        await h.Vm.WaitForIdleAsync();

        Assert.True(h.Card("invoices").IsRunning);
        Assert.True(h.Card("offers").IsRunning);
        Assert.True(h.Card("offers").IsMonitoring);
        Assert.False(h.Card("invoices").IsMonitoring);
        Assert.Equal("Running", h.Vm.Hub.StatusText);
        Assert.Equal("2 apps running \u00B7 monitoring 1", h.Vm.Summary);
        Assert.Empty(h.World.Log);
    }

    [Fact]
    public async Task SwitchingAnAppOn_StartsDockerAndTheApp()
    {
        using var h = await Harness.StartAsync();

        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.True(h.World.DockerAvailable);
        Assert.True(h.World.AppRunning("invoices"));
        Assert.Equal(DockerStatus.On, h.Vm.DockerStatus);
        Assert.Equal("Running", h.Card("invoices").StatusText);
        Assert.Equal("1 app running", h.Vm.Summary);
        Assert.False(h.Vm.IsBusy);
        Assert.Empty(h.Vm.Notices);
    }

    [Fact]
    public async Task SwitchingTheLastAppOff_StopsDocker()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
        });

        h.Card("invoices").IsRunning = false;
        await h.Vm.WaitForIdleAsync();

        Assert.False(h.World.DockerAvailable);
        Assert.Equal(DockerStatus.Off, h.Vm.DockerStatus);
    }

    [Fact]
    public async Task SwitchingMonitoringOn_StartsTheHubAndTheSidecar_WithoutTheApp()
    {
        using var h = await Harness.StartAsync();

        h.Card("offers").IsMonitoring = true;
        await h.Vm.WaitForIdleAsync();

        Assert.True(h.World.HubRunning());
        Assert.True(h.World.MonitoringRunning("offers"));
        Assert.False(h.World.AnyAppServiceRunning("offers"));
        Assert.Equal("Running", h.Vm.Hub.StatusText);
    }

    [Fact]
    public async Task Progress_IsShownAsTextFractionAndPerCardBusyText()
    {
        using var h = await Harness.StartAsync();
        var texts = new List<string>();
        var busy = new List<string?>();
        var fractions = new List<double>();
        h.Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ProgressText))
            {
                texts.Add(h.Vm.ProgressText);
            }

            if (e.PropertyName == nameof(MainViewModel.ProgressValue))
            {
                fractions.Add(h.Vm.ProgressValue);
            }
        };
        h.Card("invoices").PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppCardViewModel.BusyText))
            {
                busy.Add(h.Card("invoices").BusyText);
            }
        };
        var dockerSeen = new List<DockerStatus>();
        h.Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.DockerStatus))
            {
                dockerSeen.Add(h.Vm.DockerStatus);
            }
        };

        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.Contains("Starting Docker\u2026", texts);
        Assert.Contains(texts, t => t.StartsWith("Starting Invoices", StringComparison.Ordinal));
        Assert.Equal(["Starting\u2026", null], busy.Where(b => b is not null || true).Take(2));
        Assert.Contains(DockerStatus.Starting, dockerSeen);
        Assert.Contains(DockerStatus.On, dockerSeen);
        Assert.All(fractions.Where(f => f > 0), f => Assert.InRange(f, 0.0, 1.0));
        Assert.Equal(0, h.Vm.ProgressValue); // reset after the run
        Assert.Equal(string.Empty, h.Vm.ProgressText);
    }

    [Fact]
    public async Task ADockerStopShowsStopping_ThenOff()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
        });
        var seen = new List<DockerStatus>();
        h.Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.DockerStatus))
            {
                seen.Add(h.Vm.DockerStatus);
            }
        };

        h.Card("invoices").IsRunning = false;
        await h.Vm.WaitForIdleAsync();

        Assert.Contains(DockerStatus.Stopping, seen);
        Assert.Equal(DockerStatus.Off, seen[^1]);
    }

    [Fact]
    public async Task AFailedStart_ShowsAnError_AndTheSwitchSnapsBack()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);
        h.World.FailWhen = key => key.StartsWith("start:invoices", StringComparison.Ordinal);

        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.False(h.Card("invoices").IsRunning);
        var notice = Assert.Single(h.Vm.Notices);
        Assert.Equal(NoticeKind.Error, notice.Kind);
        Assert.Contains("Invoices", notice.Text, StringComparison.Ordinal);
        Assert.False(h.Vm.IsBusy);
    }

    [Fact]
    public async Task ADockerThatCannotStart_ShowsAnError_AndEverythingStaysOff()
    {
        using var h = await Harness.StartAsync();
        h.World.FailNext = "Docker Desktop is not installed";

        h.Card("offers").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.False(h.Card("offers").IsRunning);
        Assert.Equal(DockerStatus.Off, h.Vm.DockerStatus);
        Assert.Contains(h.Vm.Notices, n => n.Kind == NoticeKind.Error && n.Text.Contains("not installed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANotDeployedApp_IsDisabledAndExplained()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.Remove("inv", "app");
        });

        var card = h.Card("invoices");

        Assert.False(card.CanToggle);
        Assert.Equal("Not deployed yet", card.StatusText);
    }

    [Fact]
    public async Task AskingForANotDeployedApp_ShowsAnInfoNotice_NotAnError()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.Remove("inv", "app");
        });

        h.Card("invoices").IsRunning = true; // the view disables it, but a restored setting could still ask
        await h.Vm.WaitForIdleAsync();

        Assert.Contains(h.Vm.Notices, n => n.Kind == NoticeKind.Info && n.Text.Contains("no container", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Vm.Notices, n => n.Kind == NoticeKind.Error);
    }

    [Fact]
    public async Task AllOff_StopsEverythingIncludingDocker()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
            w.RunApp("offers", monitoring: true);
            w.RunHub();
        });

        await h.Vm.AllOffCommand.ExecuteAsync(null);
        await h.Vm.WaitForIdleAsync();

        Assert.False(h.World.DockerAvailable);
        Assert.All(h.Vm.Cards, c => Assert.False(c.IsRunning || c.IsMonitoring));
        Assert.Equal("Everything is off \u00B7 Docker is stopped", h.Vm.Summary);
    }

    [Fact]
    public async Task RapidToggling_EndsInTheLastStateTheUserChose()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);

        var card = h.Card("invoices");
        card.IsRunning = true;
        card.IsRunning = false;
        card.IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.True(card.IsRunning);
        Assert.True(h.World.AppRunning("invoices"));
        Assert.False(h.Vm.IsBusy);
    }

    [Fact]
    public async Task Notices_AreDeduplicated_CappedAndDismissable()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);
        h.World.FailWhen = key => key.StartsWith("start:", StringComparison.Ordinal);

        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();
        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();
        Assert.Single(h.Vm.Notices);

        h.Vm.Notices[0].DismissCommand.Execute(null);
        Assert.Empty(h.Vm.Notices);
    }

    [Fact]
    public async Task Refresh_ReflectsChangesMadeOutsideTheLauncher()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true, new MainViewModelOptions { AutoCorrectDrift = false });

        h.World.RunApp("offers");
        await h.Vm.RefreshAsync(Ct);

        Assert.Equal("Running", h.Card("offers").StatusText);
        Assert.False(h.Card("offers").IsRunning); // switches belong to the user, not to Docker
    }

    [Fact]
    public async Task Drift_ASwitchedOffAppThatComesUp_IsStoppedAgain()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);

        h.World.RunApp("invoices"); // e.g. the app's own deploy pipeline started it
        await h.Vm.RefreshAsync(Ct);

        Assert.False(h.World.AppRunning("invoices"));
        Assert.Equal("Stopped", h.Card("invoices").StatusText);
        Assert.Contains("stop:invoices:app", h.World.Log);
    }

    [Fact]
    public async Task Drift_ASwitchedOnAppThatCrashed_IsStartedAgain()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
        });

        h.World.Set("inv", "app", ContainerStatus.Exited);
        await h.Vm.RefreshAsync(Ct);

        Assert.True(h.World.AppRunning("invoices"));
    }

    [Fact]
    public async Task Drift_IsNotCorrectedRightAfterAReconcile_ButIsOnceItHasSettled()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);
        h.Card("offers").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        h.World.RunApp("invoices");
        await h.Vm.RefreshAsync(Ct);
        Assert.True(h.World.AppRunning("invoices")); // events may still be in flight

        h.Time.Advance(TimeSpan.FromSeconds(4));
        await h.Vm.RefreshAsync(Ct);
        Assert.False(h.World.AppRunning("invoices"));
    }

    [Fact]
    public async Task Drift_AfterAFailedCorrection_WaitsForTheCooldownBeforeRetrying()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);
        h.World.RunApp("invoices");
        h.World.FailWhen = key => key.StartsWith("stop:invoices", StringComparison.Ordinal);

        await h.Vm.RefreshAsync(Ct);
        var attempts = h.World.Log.Count(l => l.StartsWith("stop:invoices", StringComparison.Ordinal));
        Assert.True(attempts > 0);

        h.Time.Advance(TimeSpan.FromSeconds(10));
        await h.Vm.RefreshAsync(Ct);
        Assert.Equal(attempts, h.World.Log.Count(l => l.StartsWith("stop:invoices", StringComparison.Ordinal)));

        h.World.FailWhen = null;
        h.Time.Advance(TimeSpan.FromMinutes(2));
        await h.Vm.RefreshAsync(Ct);
        Assert.False(h.World.AppRunning("invoices"));
    }

    [Fact]
    public async Task Drift_NeverStopsDockerBecauseNothingIsSwitchedOn()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true);

        await h.Vm.RefreshAsync(Ct);

        Assert.True(h.World.DockerAvailable);
        Assert.Empty(h.World.Log);
    }

    [Fact]
    public async Task Drift_NeverRestartsDockerThatTheUserClosed()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
        });

        h.World.DockerAvailable = false; // the user quit Docker Desktop by hand
        await h.Vm.RefreshAsync(Ct);

        Assert.False(h.World.DockerAvailable);
        Assert.Empty(h.World.Log);
        Assert.Equal(DockerStatus.Off, h.Vm.DockerStatus);
    }

    [Fact]
    public async Task ASwitchCanBeFlippedFromAColdStart_EvenThoughDeploymentIsUnknownWhileDockerIsOff()
    {
        using var h = await Harness.StartAsync();

        Assert.True(h.Card("invoices").CanToggle);
        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.True(h.World.AppRunning("invoices"));
    }

    [Fact]
    public async Task Drift_CanBeSwitchedOff()
    {
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true, new MainViewModelOptions { AutoCorrectDrift = false });

        h.World.RunApp("invoices");
        await h.Vm.RefreshAsync(Ct);

        Assert.True(h.World.AppRunning("invoices"));
    }

    [Fact]
    public async Task RunAsync_ObservesUntilCancelled()
    {
        var world = new FakeWorld(FakeWorld.DefaultCatalog) { DockerAvailable = true };
        using var gateway = new ReconcileGateway(world.Catalog, new AppLauncher.Core.Reconciler.Reconciler(world.Catalog, world, world, world));
        var vm = new MainViewModel(
            world.Catalog,
            world,
            gateway,
            new ImmediateDispatcher(),
            null,
            new MainViewModelOptions { PollInterval = TimeSpan.FromMilliseconds(20), EventDebounce = TimeSpan.FromMilliseconds(1), AutoCorrectDrift = false });
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var loop = vm.RunAsync(cts.Token);
        await WaitUntil(() => !vm.IsLoading);

        world.RunApp("offers");
        await WaitUntil(() => vm.Cards.Single(c => c.Id == "offers").StatusText == "Running");

        await cts.CancelAsync();
        await loop.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition was not met in time");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task MonitoringSwitchOfAnAppWithoutASidecar_StaysOn_AfterRefreshes_AndRegistersItsTarget()
    {
        using var h = await Harness.StartAsync();

        h.Card("invoices").IsMonitoring = true;
        await h.Vm.WaitForIdleAsync();
        await h.Vm.RefreshAsync(Ct);

        Assert.True(h.Card("invoices").IsMonitoring);
        Assert.Contains("invoices", h.World.Targets);
        Assert.True(h.World.HubRunning());
    }

    [Fact]
    public async Task SwitchingMonitoringOff_RemovesTheTarget_AndStopsTheHub()
    {
        using var h = await Harness.StartAsync();
        h.Card("invoices").IsMonitoring = true;
        await h.Vm.WaitForIdleAsync();

        h.Card("invoices").IsMonitoring = false;
        await h.Vm.WaitForIdleAsync();

        Assert.Empty(h.World.Targets);
        Assert.False(h.World.HubAnyRunning());
        Assert.False(h.World.DockerAvailable);
    }

    [Fact]
    public async Task OnRestartOfTheLauncher_ARunningMonitoredSetup_IsAdoptedUnchanged()
    {
        using var h = await Harness.StartAsync(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
            w.RunHub();
            w.Targets.Add("invoices");
        });

        Assert.True(h.Card("invoices").IsRunning);
        Assert.True(h.Card("invoices").IsMonitoring);
        Assert.DoesNotContain(h.World.Log, l => l.StartsWith("unregister", StringComparison.Ordinal));
    }

    private sealed class RecordingDiagnostics : IDiagnostics
    {
        public List<string> Lines { get; } = [];

        public void LogInfo(string message) => Lines.Add("INF " + message);

        public void LogError(string message) => Lines.Add("ERR " + message);
    }

    [Fact]
    public async Task ASuccessfulRun_IsLogged_WithItsStepsAndTheResult()
    {
        var log = new RecordingDiagnostics();
        using var h = await Harness.StartAsync(diagnostics: log);

        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.Contains(log.Lines, l => l.Contains("start-docker: Started", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.Contains("start:invoices:app: Succeeded", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.Contains("reconcile (user request) finished: converged=True", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, l => l.StartsWith("ERR", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedStep_IsLoggedAsAnError_WithTheReason_EvenWhenARetrySucceeds()
    {
        var log = new RecordingDiagnostics();
        using var h = await Harness.StartAsync(w => w.DockerAvailable = true, diagnostics: log);
        h.World.FailNext = "compose exploded";

        h.Card("invoices").IsRunning = true;
        await h.Vm.WaitForIdleAsync();

        Assert.Contains(log.Lines, l => l.StartsWith("ERR pass 1", StringComparison.Ordinal) && l.Contains("compose exploded", StringComparison.Ordinal));
    }
}
