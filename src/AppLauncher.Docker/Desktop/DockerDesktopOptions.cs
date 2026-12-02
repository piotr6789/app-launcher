namespace AppLauncher.Docker.Desktop;

/// <summary>What to do with the Docker Desktop dashboard window when Docker starts.</summary>
public enum DockerWindowMode
{
    /// <summary>Hide it completely; it stays reachable from the tray icon.</summary>
    Hide,

    /// <summary>Minimize it to the taskbar.</summary>
    Minimize,

    /// <summary>Do not touch it.</summary>
    Leave,
}

public sealed record DockerDesktopOptions
{
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(3);

    public TimeSpan StopTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    public DockerWindowMode WindowMode { get; init; } = DockerWindowMode.Hide;

    /// <summary>Also run <c>wsl --shutdown</c> after stopping, to hand the VM memory back to Windows at once.</summary>
    public bool ShutdownWsl { get; init; }
}
