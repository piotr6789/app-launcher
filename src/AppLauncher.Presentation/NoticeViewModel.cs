using CommunityToolkit.Mvvm.Input;

namespace AppLauncher.Presentation;

public enum NoticeKind
{
    Info,
    Error,
}

/// <summary>A message for the user: a failed step or something the launcher cannot fix itself.</summary>
public sealed class NoticeViewModel
{
    public NoticeViewModel(NoticeKind kind, string text, Action<NoticeViewModel>? dismiss = null)
    {
        Kind = kind;
        Text = text;
        DismissCommand = new RelayCommand(() => dismiss?.Invoke(this));
    }

    public NoticeKind Kind { get; }

    public string Text { get; }

    public bool IsError => Kind == NoticeKind.Error;

    public RelayCommand DismissCommand { get; }
}

/// <summary>What Docker itself is doing, shown as a pill in the header.</summary>
public enum DockerStatus
{
    Unknown,
    Off,
    Starting,
    On,
    Stopping,
}
