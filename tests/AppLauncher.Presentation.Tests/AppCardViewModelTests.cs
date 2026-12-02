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
    [InlineData(AppPhase.Starting, "Starting\u2026")]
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

        card.BusyText = "Starting\u2026";

        Assert.Equal("Starting\u2026", card.StatusText);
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
        Assert.Equal("service 'a' is unhealthy \u00B7 service 'b' has no container", card.Problems);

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

    private sealed class RecordingShell : IShell
    {
        public List<string> Opened { get; } = [];

        public void OpenUrl(string url) => Opened.Add(url);
    }

    [Fact]
    public void Open_UsesTheShell_AndIsOfferedOnlyWhileTheAppRuns()
    {
        var shell = new RecordingShell();
        var definition = new AppDefinition
        {
            Id = "web",
            DisplayName = "Web",
            RepoPath = "r",
            ComposeProject = "web",
            Url = "http://localhost:8000",
            Services = [new ServiceDefinition("app")],
        };
        var card = new AppCardViewModel(definition, 0, shell: shell);

        card.ApplyObserved(State(AppPhase.Stopped), true);
        Assert.True(card.HasUrl);
        Assert.False(card.CanOpen);

        card.ApplyObserved(State(AppPhase.Running), true);
        Assert.True(card.CanOpen);

        card.OpenCommand.Execute(null);
        Assert.Equal(["http://localhost:8000"], shell.Opened);
    }

    [Fact]
    public void Open_WithoutAUrl_DoesNothing()
    {
        var shell = new RecordingShell();
        var card = new AppCardViewModel(NewCard().Definition, 0, shell: shell);

        card.OpenCommand.Execute(null);

        Assert.Empty(shell.Opened);
        Assert.False(card.HasUrl);
        Assert.Equal("D", card.Initial);
    }
}
