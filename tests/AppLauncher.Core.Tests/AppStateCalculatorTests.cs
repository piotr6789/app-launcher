using AppLauncher.Core.Docker;
using AppLauncher.Core.Tests.Support;
using static AppLauncher.Core.Docker.ContainerHealth;
using static AppLauncher.Core.Docker.ContainerStatus;
using static AppLauncher.Core.Tests.Support.TestApps;

namespace AppLauncher.Core.Tests;

public class AppStateCalculatorTests
{
    private static AppRuntimeState Calc(params ContainerInfo[] containers) =>
        AppStateCalculator.Calculate(Offers, containers);

    [Fact]
    public void NoContainers_IsNotDeployed()
    {
        Assert.Equal(AppPhase.NotDeployed, Calc().Phase);
    }

    [Fact]
    public void ContainersOfOtherProjects_AreIgnored()
    {
        var state = Calc(Container("agent", Running, project: "other"), Container("bot", Running, project: "other"));

        Assert.Equal(AppPhase.NotDeployed, state.Phase);
    }

    [Fact]
    public void AllAppServicesRunning_IsRunning()
    {
        var state = Calc(Container("agent", Running, Healthy), Container("bot", Running));

        Assert.Equal(AppPhase.Running, state.Phase);
        Assert.Empty(state.Problems);
    }

    [Fact]
    public void AllAppServicesExited_IsStopped()
    {
        var state = Calc(Container("agent", Exited), Container("bot", Exited));

        Assert.Equal(AppPhase.Stopped, state.Phase);
    }

    [Fact]
    public void RunningButHealthcheckStarting_IsStarting()
    {
        var state = Calc(Container("agent", Running, ContainerHealth.Starting), Container("bot", Running));

        Assert.Equal(AppPhase.Starting, state.Phase);
    }

    [Fact]
    public void UnhealthyService_IsDegradedWithProblem()
    {
        var state = Calc(Container("agent", Running, Unhealthy), Container("bot", Running));

        Assert.Equal(AppPhase.Degraded, state.Phase);
        Assert.Contains(state.Problems, p => p.Contains("agent", StringComparison.Ordinal) && p.Contains("unhealthy", StringComparison.Ordinal));
    }

    [Fact]
    public void OneRunningOneStopped_IsDegraded()
    {
        var state = Calc(Container("agent", Running), Container("bot", Exited));

        Assert.Equal(AppPhase.Degraded, state.Phase);
        Assert.NotEmpty(state.Problems);
    }

    [Fact]
    public void RestartingContainer_IsDegraded()
    {
        var state = Calc(Container("agent", Restarting), Container("bot", Running));

        Assert.Equal(AppPhase.Degraded, state.Phase);
    }

    [Fact]
    public void MissingServiceContainer_IsDegraded()
    {
        var state = Calc(Container("agent", Running));

        Assert.Equal(AppPhase.Degraded, state.Phase);
        Assert.Contains(state.Problems, p => p.Contains("bot", StringComparison.Ordinal));
    }

    [Fact]
    public void WorstContainerOfAServiceWins()
    {
        var state = Calc(Container("agent", Running), Container("agent", Restarting), Container("bot", Running));

        Assert.Equal(AppPhase.Degraded, state.Phase);
    }

    [Theory]
    [InlineData(ContainerStatus.Running, true)]
    [InlineData(ContainerStatus.Exited, false)]
    public void MonitoringSidecar_IsTrackedSeparately(ContainerStatus metrics, bool expected)
    {
        var state = Calc(Container("agent", Running), Container("bot", Running), Container("metrics", metrics));

        Assert.Equal(AppPhase.Running, state.Phase);
        Assert.Equal(expected, state.MonitoringRunning);
    }

    [Fact]
    public void StoppedApp_CanStillHaveMonitoringRunning()
    {
        var state = Calc(Container("agent", Exited), Container("bot", Exited), Container("metrics", Running));

        Assert.Equal(AppPhase.Stopped, state.Phase);
        Assert.True(state.MonitoringRunning);
    }
}
