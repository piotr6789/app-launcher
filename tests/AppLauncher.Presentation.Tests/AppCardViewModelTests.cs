using AppLauncher.Core.Catalog;
using AppLauncher.Core.Docker;

namespace AppLauncher.Presentation.Tests;

public class AppCardViewModelTests
{
    private static AppCardViewModel NewCard(bool hub = false) => new(
        new AppDefinition { Id = "demo", DisplayName = "Demo", Description = "d", RepoPath = "r", ComposeProject = "demo", Services = [new ServiceDefinition("web")] },
        accentIndex: 2,
        isHub: hub);

    private static AppRuntimeState State(AppPhase phase, bool monitoring = false, params string[] problems) => new(phase, monitoring, problems);

    [Fact]
    public void BeforeFirstObservation_StatusIsEmpty()
    {
        var card = NewCard();

        Assert.False(card.IsKnown);
        Assert.Equal(string.Empty, card.StatusText);
        Assert.False(card.IsNotDeployed);
    }

    [Theory]
    [InlineData(AppPhase.NotDeployed, "Not deployed yet")]
    [InlineData(AppPhase.Stopped, "Stopped")]
    [InlineData(AppPhase.Starting, "Startingâ€¦")]
    [InlineData(AppPhase.Running, "Running")]
    [InlineData(AppPhase.Degraded, "Needs attention")]
    public void StatusText_FollowsThePhase(AppPhase phase, string expected)
    {
        var card = NewCard();

        card.ApplyObserved(State(phase), dockerUp: true);

        Assert.Equal(expected, card.StatusText);
    }

    [Fact]
    public void BusyText_WinsOverThePhase_AndMarksTheCardAsWorking()
    {
        var card = NewCard();
        card.ApplyObserved(State(AppPhase.Stopped), true);

        card.BusyText = "Startingâ€¦";

        Assert.Equal("Startingâ€¦", card.StatusText);
        Assert.True(card.IsWorking);

        card.BusyText = null;
        Assert.Equal("Stopped", card.StatusText);
        Assert.False(card.IsWorking);
    }

    [Fact]
    public void DockerDown_EveryCardReadsStopped_BecauseDeploymentCannotBeKnown()
    {
        var running = NewCard();
        running.ApplyObserved(State(AppPhase.Running), dockerUp: false);
        var missing = NewCard();
        missing.ApplyObserved(State(AppPhase.NotDeployed), dockerUp: false);

        Assert.Equal("Stopped", running.StatusText);
        Assert.Equal("Stopped", missing.StatusText);
        Assert.True(missing.CanToggle);
    }

    [Fact]
    public void NotDeployed_DisablesTheSwitches_ButOtherPhasesDoNot()
    {
        var card = NewCard();

        card.ApplyObserved(State(AppPhase.NotDeployed), true);
        Assert.False(card.CanToggle);

        card.ApplyObserved(State(AppPhase.Stopped), true);
        Assert.True(card.CanToggle);
    }

    [Fact]
    public void Hub_NeverHasSwitches()
    {
        var hub = NewCard(hub: true);
        hub.ApplyObserved(State(AppPhase.Running), true);

        Assert.False(hub.CanToggle);
        Assert.True(hub.IsActive);
    }

    [Fact]
    public void Problems_AreJoined_AndHiddenWhileDockerIsDown()
    {
        var card = NewCard();

        card.ApplyObserved(State(AppPhase.Degraded, false, "service 'a' is unhealthy", "service 'b' has no container"), true);
        Assert.Equal("service 'a' is unhealthy Â· service 'b' has no container", card.Problems);

        card.ApplyObserved(State(AppPhase.Degraded, false, "x"), false);
        Assert.Equal(string.Empty, card.Problems);
    }

    [Fact]
    public void UserChange_RaisesTheEvent_ButSetSwitchesDoesNot()
    {
        var card = NewCard();
        var raised = 0;
        card.UserChangedSwitches += (_, _) => raised++;

        card.SetSwitches(true, true);
        Assert.Equal(0, raised);
        Assert.True(card.IsRunning);
        Assert.True(card.IsMonitoring);

        card.IsRunning = false;
        card.IsMonitoring = false;
        Assert.Equal(2, raised);
    }

    [Fact]
    public void PropertyChanges_AreRaisedForDerivedProperties()
    {
        var card = NewCard();
        var changed = new List<string?>();
        card.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        card.ApplyObserved(State(AppPhase.Running), true);

        Assert.Contains("StatusText", changed);
        Assert.Contains("IsActive", changed);
    }
}
