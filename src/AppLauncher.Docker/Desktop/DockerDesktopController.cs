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
                await KeepWindowHiddenForAWhileAsync(cancellationToken).ConfigureAwait(false);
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
            await ShutdownWslIfOnlyDockerUsesItAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <c>wsl --shutdown</c> hands the VM memory back at once (about 1 GB that otherwise lingers),
    /// but it also stops every other WSL distribution, so it only runs when nothing but Docker's own
    /// distributions is running. Any doubt means no shutdown; failures are ignored (Docker is already stopped).
    /// </summary>
    private async Task ShutdownWslIfOnlyDockerUsesItAsync(CancellationToken cancellationToken)
    {
        try
        {
            var running = await _processes
                .RunAsync("wsl", ["--list", "--running", "--quiet"], null, new Dictionary<string, string>(), cancellationToken)
                .ConfigureAwait(false);
            if (!running.Succeeded || HasOtherRunningDistribution(running.StandardOutput))
            {
                return;
            }

            await _processes.RunAsync("wsl", ["--shutdown"], null, new Dictionary<string, string>(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // best effort only
        }
    }

    /// <summary>
    /// True when the list of running distributions names anything but docker-desktop*. The output is
    /// UTF-16 (NUL characters are removed). Lines containing whitespace are messages such as "There are
    /// no running distributions", not names, and are ignored.
    /// </summary>
    public static bool HasOtherRunningDistribution(string wslOutput) =>
        wslOutput
            .Replace("\0", string.Empty, StringComparison.Ordinal)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !line.Any(char.IsWhiteSpace))
            .Any(name => !name.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase));
    // The dashboard also opens a few seconds after the engine is ready; keep applying the mode for the grace period.
    private async Task KeepWindowHiddenForAWhileAsync(CancellationToken cancellationToken)
    {
        if (_options.WindowMode == DockerWindowMode.Leave)
        {
            return;
        }

        for (var poll = 0; poll < MaxPolls(_options.WindowGrace); poll++)
        {
            TryApplyWindowMode();
            await _delay(_options.PollInterval, cancellationToken).ConfigureAwait(false);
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
