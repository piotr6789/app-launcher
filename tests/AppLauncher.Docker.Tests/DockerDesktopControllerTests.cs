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

        Assert.Equal(["docker desktop stop --timeout 10"], s.Commands);
        Assert.False(s.EngineUp);
    }

    [Fact]
    public async Task Stop_WithShutdownWsl_RunsItAfterwards_AndIgnoresItsFailure()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false };
        var options = new DockerDesktopOptions { ShutdownWsl = true, StopTimeout = TimeSpan.FromSeconds(10) };

        await Create(s, options).StopAsync(Ct);

        Assert.Equal(["docker desktop stop --timeout 10", "wsl --shutdown"], s.Commands);
    }

    [Fact]
    public async Task Stop_WithoutShutdownWsl_NeverTouchesWsl()
    {
        var s = new Scenario { EngineUp = true, ChangeAfterChecks = 1, EngineAfterChange = false };

        await Create(s).StopAsync(Ct);

        Assert.DoesNotContain(s.Commands, c => c.StartsWith("wsl", StringComparison.Ordinal));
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
