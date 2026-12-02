namespace AppLauncher.Presentation;

public enum NoticeKind
{
    Info,
    Error,
}

/// <summary>A message for the user: a failed step or something the launcher cannot fix itself.</summary>
public sealed record NoticeViewModel(NoticeKind Kind, string Text);

/// <summary>What Docker itself is doing, shown as a pill in the header.</summary>
public enum DockerStatus
{
    Unknown,
    Off,
    Starting,
    On,
    Stopping,
}
