using AppLauncher.Core.Compose;
using AppLauncher.Core.Docker;
using AppLauncher.Docker.Desktop;

namespace AppLauncher.Docker.Tests;

public class DockerDesktopControllerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Scenario : IDockerEngine, IProcessRunner, IDockerWindows
    {
        public bool EngineUp { get; set; }

        /// <summary>The engine flips to this state after the given number of availability checks (-1 = never).</summary>
        public int ChangeAfterChecks { get; set; } = -1;

        public bool EngineAfterChange { get; set; }

        public int Checks { get; private set; }

        public List<string> Commands { get; } = [];

        public ProcessResult CliResult { get; set; } = new(0, string.Empty, string.Empty);

        public bool CliThrows { get; set; }

        public bool WindowsThrow { get; set; }

        public string WslListing { get; set; } = string.Empty;

        public bool WslFails { get; set; }

        public List<DockerWindowMode> WindowCalls { get; } = [];

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        {
            Checks++;
            if (ChangeAfterChecks >= 0 && Checks > ChangeAfterChecks)
            {
                EngineUp = EngineAfterChange;
            }

            return Task.FromResult(EngineUp);
        }

        public Task<IReadOnlyList<ContainerInfo>> ListContainersAsync(string? composeProject = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ContainerInfo>>([]);

        public async IAsyncEnumerable<ContainerEvent> WatchEventsAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task<ProcessResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            string? workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            CancellationToken cancellationToken = default)
        {
            Commands.Add($"{executable} {string.Join(' ', arguments)}");
            if (CliThrows)
            {
                throw new System.ComponentModel.Win32Exception("The system cannot find the file specified");
            }

            if (executable == "wsl")
            {
                return Task.FromResult(WslFails ? new ProcessResult(1, string.Empty, "wsl error") : new ProcessResult(0, WslListing, string.Empty));
            }

            return Task.FromResult(CliResult);
        }

        public int Apply(DockerWindowMode mode)
        {
            WindowCalls.Add(mode);
            return WindowsThrow ? throw new InvalidOperationException("window API failed") : 1;
        }
    }

    private static DockerDesktopController Create(Scenario s, DockerDesktopOptions? options = null) =>
        new(s, s, s, options ?? new DockerDesktopOptions { PollInterval = TimeSpan.FromSeconds(1), StartTimeout = TimeSpan.FromSeconds(10), StopTimeout = TimeSpan.FromSeconds(10) }, (_, _) => Task.CompletedTask);

    [Fact]
    public async Task Start_WhenEngineAlreadyUp_DoesNothing()
    {
        var s = new Scenario { EngineUp = true };

        await Create(s).StartAsync(Ct);

        Assert.Empty(s.Commands);
        Assert.Empty(s.WindowCalls);
    }

    [Fact]
    public async Task Start_RunsDetachedCliAndWaitsForTheEngine()
    {
        var s = new Scenario { ChangeAfterChecks = 4, EngineAfterChange = true };

        await Create(s).StartAsync(Ct);

        Assert.Equal(["docker desktop start --detach"], s.Commands);
        Assert.True(s.EngineUp);
        Assert.True(s.Checks >= 5);
    }

    [Fact]
    public async Task Start_HidesTheDashboardWhileWaitingAndOnceMoreWhenReady()
    {
        var s = new Scenario { ChangeAfterChecks = 3, EngineAfterChange = true };

        await Create(s).StartAsync(Ct);

        Assert.True(s.WindowCalls.Count >= 4);
        Assert.All(s.WindowCalls, m => Assert.Equal(DockerWindowMode.Hide, m));
    }

    [Fact]
    public async Task Start_KeepsApplyingTheWindowModeDuringTheGracePeriodAfterTheEngineIsReady()
    {
        var s = new Scenario { ChangeAfterChecks = 1, EngineAfterChange = true };
        var options = new DockerDesktopOptions { WindowGrace = TimeSpan.FromSeconds(5), PollInterval = TimeSpan.FromSeconds(1) };

        await Create(s, options).StartAsync(Ct);

        Assert.InRange(s.WindowCalls.Count, 6, 8); // one before ready + five in the grace period
    }

    [Fact]
    public async Task Start_ModeLeave_NeverTouchesWindowsAndSkipsTheGracePeriod()
    {
        var s = new Scenario { ChangeAfterChecks = 1, EngineAfterChange = true };
        var options = new DockerDesktopOptions { WindowMode = DockerWindowMode.Leave };

        await Create(s, options).StartAsync(Ct);

        Assert.All(s.WindowCalls, m => Assert.Equal(DockerWindowMode.Leave, m));
    }

    [Fact]
    public async Task Start_WithModeMinimize_UsesIt()
    {
        var s = new Scenario { ChangeAfterChecks = 2, EngineAfterChange = true };
        var options = new DockerDesktopOptions { WindowMode = DockerWindowMode.Minimize };

        await Create(s, options).StartAsync(Ct);

        Assert.All(s.WindowCalls, m => Assert.Equal(DockerWindowMode.Minimize, m));
    }

    [Fact]
    public async Task Start_WindowFailure_IsIgnored()
    {
        var s = new Scenario { ChangeAfterChecks = 2, EngineAfterChange = true, WindowsThrow = true };

        await Create(s).StartAsync(Ct);

        Assert.True(s.EngineUp);
    }

    [Fact]
    public async Task Start_TimesOutWithAHelpfulMessage_AfterABoundedNumberOfPolls()
    {
        var s = new Scenario();

        var ex = await Assert.ThrowsAsync<DockerDesktopException>(() => Create(s).StartAsync(Ct));

        Assert.Contains("did not become ready within 10 s", ex.Message, StringComparison.Ordinal);
        Assert.InRange(s.Checks, 10, 12);
    }

    [Fact]
    public async Task Start_CliFailure_ReportsStderr()
    {
        var s = new Scenario { CliResult = new ProcessResult(1, string.Empty, "Docker Desktop is not installed\n") };

        var ex = await Assert.ThrowsAsync<DockerDesktopException>(() => Create(s).StartAsync(Ct));

        Assert.Contains("not installed", ex.Message, StringComparison.Ordinal);
        Assert.Contains("start", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_CliMissing_ReportsAFriendlyError()
    {
        var s = new Scenario { CliThrows = true };

        var ex = await Assert.ThrowsAsync<DockerDesktopException>(() => Create(s).StartAsync(Ct));

        Assert.Contains("PATH", ex.Message, StringComparison.Ordinal);
        Assert.IsType<System.ComponentModel.Win32Exception>(ex.InnerException);
    }

    [Fact]
    public async Task Start_Cancelled_Throws()
    {
        var s = new Scenario();
        using var cts = new CancellationTokenSource();
        var controller = new DockerDesktopController(s, s, s, null, async (_, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => controller.StartAsync(cts.Token));
    }

    [Fact]
    public async Task Stop_WhenEngineAlreadyDown_DoesNothing()
    {
        var s = new Scenario { EngineUp = false };

        await Create(s).StopAsync(Ct);

        Assert.Empty(s.Commands);
    }

    [Fact]
    public async Task Stop_RunsCliWithTimeoutAndWaitsUntilTheEngineIsGone()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 3, EngineAfterChange = false };

        await Create(s).StopAsync(Ct);

        Assert.Equal("docker desktop stop --timeout 10", s.Commands[0]);
        Assert.False(s.EngineUp);
    }

    [Fact]
    public async Task Stop_ShutsDownWsl_WhenOnlyDockerUsesIt()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false, WslListing = "d\0o\0c\0k\0e\0r\0-\0d\0e\0s\0k\0t\0o\0p\0\r\0\n\0" };

        await Create(s).StopAsync(Ct);

        Assert.Equal(["docker desktop stop --timeout 10", "wsl --list --running --quiet", "wsl --shutdown"], s.Commands);
    }

    [Theory]
    [InlineData("")]
    [InlineData("There are no running distributions.\r\n")]
    [InlineData("docker-desktop\r\ndocker-desktop-data\r\n")]
    public async Task Stop_ShutsDownWsl_WhenNoOtherDistributionRuns(string listing)
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false, WslListing = listing };

        await Create(s).StopAsync(Ct);

        Assert.Contains("wsl --shutdown", s.Commands);
    }

    [Fact]
    public async Task Stop_DoesNotShutDownWsl_WhenAnotherDistributionRuns()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false, WslListing = "Ubuntu-20.04\r\ndocker-desktop\r\n" };

        await Create(s).StopAsync(Ct);

        Assert.DoesNotContain("wsl --shutdown", s.Commands);
    }

    [Fact]
    public async Task Stop_DoesNotShutDownWsl_WhenTheListingFails()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false, WslFails = true };

        await Create(s).StopAsync(Ct);

        Assert.DoesNotContain("wsl --shutdown", s.Commands);
    }

    [Fact]
    public async Task Stop_WithShutdownWslDisabled_NeverTouchesWsl()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false };

        await Create(s, new DockerDesktopOptions { ShutdownWsl = false, StopTimeout = TimeSpan.FromSeconds(10) }).StopAsync(Ct);

        Assert.DoesNotContain(s.Commands, c => c.StartsWith("wsl", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("docker-desktop", false)]
    [InlineData("Ubuntu-20.04", true)]
    [InlineData("docker-desktop\r\nDebian\r\n", true)]
    [InlineData("There are no running distributions.", false)]
    public void HasOtherRunningDistribution_Parses(string output, bool expected)
    {
        Assert.Equal(expected, DockerDesktopController.HasOtherRunningDistribution(output));
    }
    [Fact]
    public async Task Stop_CliFailure_Throws()
    {
        var s = new Scenario { EngineUp = true, CliResult = new ProcessResult(1, string.Empty, "timed out") };

        var ex = await Assert.ThrowsAsync<DockerDesktopException>(() => Create(s).StopAsync(Ct));

        Assert.Contains("stop failed", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stop_EngineKeepsAnswering_TimesOut()
    {
        var s = new Scenario { EngineUp = true };

        var ex = await Assert.ThrowsAsync<DockerDesktopException>(() => Create(s).StopAsync(Ct));

        Assert.Contains("still answers", ex.Message, StringComparison.Ordinal);
    }
}
