using System.Runtime.Versioning;
using AppLauncher.Docker.Desktop;

namespace AppLauncher.Docker.Tests;

/// <summary>
/// Stops and starts the REAL Docker Desktop, which interrupts every running container for a minute.
/// Skipped unless APPLAUNCHER_LIVE_DOCKER_DESKTOP=1 is set, so no normal test run ever touches it.
/// </summary>
[SupportedOSPlatform("windows")]
public class DockerDesktopLiveTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("APPLAUNCHER_LIVE_DOCKER_DESKTOP") == "1";

    [Fact]
    public async Task StopThenStart_RealDockerDesktop_RoundTrips()
    {
        Assert.SkipUnless(Enabled, "Set APPLAUNCHER_LIVE_DOCKER_DESKTOP=1 to stop and start the real Docker Desktop");
        var ct = TestContext.Current.CancellationToken;
        using var engine = new DockerEngine();
        var controller = new DockerDesktopController(new CliProcessRunner(), engine, new Win32DockerWindows());

        await controller.StopAsync(ct);
        Assert.False(await engine.IsAvailableAsync(ct));

        await controller.StartAsync(ct);
        Assert.True(await engine.IsAvailableAsync(ct));

        // the dashboard must not be sitting on screen after a launcher-initiated start
        Assert.Equal(0, Win32DockerWindows.CountVisible());
    }
}
