using AppLauncher.Core.Compose;
using AppLauncher.Core.Docker;
using AppLauncher.Core.Reconciler;

namespace AppLauncher.Docker.Desktop;

public sealed class DockerDesktopException : Exception
{
    public DockerDesktopException(string message)
        : base(message)
    {
    }

    public DockerDesktopException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Starts and stops Docker Desktop through its own CLI (<c>docker desktop start|stop</c>) and waits
/// until the engine really answers (or really stopped answering), so the reconciler can rely on it.
/// </summary>
public sealed class DockerDesktopController : IDockerDesktop
{
    private readonly IProcessRunner _processes;
    private readonly IDockerEngine _engine;
    private readonly IDockerWindows _windows;
    private readonly DockerDesktopOptions _options;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public DockerDesktopController(
        IProcessRunner processes,
        IDockerEngine engine,
        IDockerWindows windows,
        DockerDesktopOptions? options = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _processes = processes;
        _engine = engine;
        _windows = windows;
        _options = options ?? new DockerDesktopOptions();
        _delay = delay ?? Task.Delay;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (await _engine.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        await RunDockerAsync(["desktop", "start", "--detach"], "start", cancellationToken).ConfigureAwait(false);

        for (var poll = 0; poll < MaxPolls(_options.StartTimeout); poll++)
        {
            TryApplyWindowMode();
            if (await _engine.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
            {
                TryApplyWindowMode(); // the dashboard may open just as the engine becomes ready
                return;
            }

            await _delay(_options.PollInterval, cancellationToken).ConfigureAwait(false);
        }

        throw new DockerDesktopException(
            $"Docker did not become ready within {_options.StartTimeout.TotalSeconds:0} s. Open Docker Desktop once to check for a pending prompt or update.");
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (!await _engine.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        await RunDockerAsync(
            ["desktop", "stop", "--timeout", ((int)_options.StopTimeout.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture)],
            "stop",
            cancellationToken).ConfigureAwait(false);

        var stopped = false;
        for (var poll = 0; poll < MaxPolls(_options.StopTimeout) && !stopped; poll++)
        {
            stopped = !await _engine.IsAvailableAsync(cancellationToken).ConfigureAwait(false);
            if (!stopped)
            {
                await _delay(_options.PollInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!stopped)
        {
            throw new DockerDesktopException($"Docker still answers {_options.StopTimeout.TotalSeconds:0} s after the stop command.");
        }

        if (_options.ShutdownWsl)
        {
            // Best effort: hand the VM memory back to Windows immediately.
            try
            {
                await _processes.RunAsync("wsl", ["--shutdown"], null, new Dictionary<string, string>(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // ignored on purpose: Docker is already stopped
            }
        }
    }

    private int MaxPolls(TimeSpan timeout) =>
        Math.Max(1, (int)Math.Ceiling(timeout.TotalMilliseconds / Math.Max(1, _options.PollInterval.TotalMilliseconds)));

    private void TryApplyWindowMode()
    {
        try
        {
            _windows.Apply(_options.WindowMode);
        }
        catch (Exception)
        {
            // cosmetic only: a failure to hide the window must never fail the start
        }
    }

    private async Task RunDockerAsync(string[] args, string verb, CancellationToken cancellationToken)
    {
        ProcessResult result;
        try
        {
            result = await _processes.RunAsync("docker", args, null, new Dictionary<string, string>(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DockerDesktopException("The docker command could not be run. Is Docker Desktop installed and on PATH?", ex);
        }

        if (!result.Succeeded)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            throw new DockerDesktopException($"docker desktop {verb} failed (exit {result.ExitCode}): {detail.Trim()}");
        }
    }
}
