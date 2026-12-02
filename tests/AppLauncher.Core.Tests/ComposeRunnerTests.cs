using AppLauncher.Core.Catalog;
using AppLauncher.Core.Compose;
using AppLauncher.Core.Tests.Support;

namespace AppLauncher.Core.Tests;

public class ComposeRunnerTests
{
    private sealed class FakeProcessRunner(ProcessResult result) : IProcessRunner
    {
        public string? Executable { get; private set; }

        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public string? WorkingDirectory { get; private set; }

        public IReadOnlyDictionary<string, string> Environment { get; private set; } = new Dictionary<string, string>();

        public Task<ProcessResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            string? workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            CancellationToken cancellationToken = default)
        {
            Executable = executable;
            Arguments = arguments;
            WorkingDirectory = workingDirectory;
            Environment = environment;
            return Task.FromResult(result);
        }
    }

    [Fact]
    public void Build_StopAllServices()
    {
        var command = ComposeCommandBuilder.Build(TestApps.Offers, ComposeVerb.Stop);

        Assert.Equal(
            ["compose", "-p", "offers-agent", "-f", Path.Combine(@"C:\repo\offers", "docker-compose.yml"), "stop"],
            command.Arguments);
        Assert.Equal(@"C:\repo\offers", command.WorkingDirectory);
        Assert.Equal(@"C:\prod\offers", command.Environment["AGENT_HOME"]);
    }

    [Fact]
    public void Build_StartSelectedServices()
    {
        var command = ComposeCommandBuilder.Build(TestApps.Offers, ComposeVerb.Start, ["metrics"]);

        Assert.Equal(["start", "metrics"], command.Arguments.TakeLast(2));
    }

    [Fact]
    public void Build_PassesEnvFileByPathOnly()
    {
        var hub = TestApps.Offers with { PassEnvFile = true };

        var command = ComposeCommandBuilder.Build(hub, ComposeVerb.Start);

        var index = command.Arguments.ToList().IndexOf("--env-file");
        Assert.True(index > 0);
        Assert.Equal(Path.Combine(@"C:\prod\offers", ".env"), command.Arguments[index + 1]);
    }

    [Fact]
    public void Build_WithoutHome_SetsNoEnvironment()
    {
        var app = TestApps.Offers with { HomeVariable = null, HomePath = null };

        Assert.Empty(ComposeCommandBuilder.Build(app, ComposeVerb.Start).Environment);
    }

    [Fact]
    public async Task StopAsync_RunsDockerWithBuiltArguments()
    {
        var fake = new FakeProcessRunner(new ProcessResult(0, string.Empty, string.Empty));

        await new ComposeRunner(fake).StopAsync(TestApps.Offers, ["agent", "bot"], TestContext.Current.CancellationToken);

        Assert.Equal("docker", fake.Executable);
        Assert.Equal(["stop", "agent", "bot"], fake.Arguments.TakeLast(3));
        Assert.Equal(@"C:\repo\offers", fake.WorkingDirectory);
    }

    [Fact]
    public async Task StartAsync_FailureIncludesStderr()
    {
        var fake = new FakeProcessRunner(new ProcessResult(1, string.Empty, "no container found\n"));

        var ex = await Assert.ThrowsAsync<ComposeException>(() => new ComposeRunner(fake).StartAsync(TestApps.Offers, null, TestContext.Current.CancellationToken));

        Assert.Contains("no container found", ex.Message, StringComparison.Ordinal);
        Assert.Contains("offers", ex.Message, StringComparison.Ordinal);
    }
}
