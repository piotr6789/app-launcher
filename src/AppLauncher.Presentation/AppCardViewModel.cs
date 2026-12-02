using AppLauncher.Core.Catalog;
using AppLauncher.Core.Docker;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AppLauncher.Presentation;

/// <summary>One app (or the read-only monitoring hub) as a card with its two switches.</summary>
public sealed partial class AppCardViewModel : ObservableObject
{
    private bool _suppressUserChange;

    public AppCardViewModel(AppDefinition definition, int accentIndex, bool isHub = false)
    {
        Definition = definition;
        AccentIndex = accentIndex;
        IsHub = isHub;
    }

    /// <summary>Raised when the user (not the launcher itself) flips a switch.</summary>
    public event EventHandler? UserChangedSwitches;

    public AppDefinition Definition { get; }

    public string Id => Definition.Id;

    public string Name => Definition.DisplayName;

    public string Description => Definition.Description;

    /// <summary>Index into the pastel accent palette, so every card has its own colour.</summary>
    public int AccentIndex { get; }

    /// <summary>The hub has no switches: it follows the apps' Monitoring switches.</summary>
    public bool IsHub { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsNotDeployed), nameof(CanToggle), nameof(IsActive))]
    private AppPhase _phase = AppPhase.NotDeployed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsWorking))]
    private string? _busyText;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isMonitoring;

    [ObservableProperty]
    private bool _isKnown;

    [ObservableProperty]
    private string _problems = string.Empty;

    /// <summary>True while a reconcile step for this card is running.</summary>
    public bool IsWorking => BusyText is not null;

    public bool IsNotDeployed => IsKnown && Phase == AppPhase.NotDeployed;

    /// <summary>The switches are disabled for apps that were never deployed (the launcher cannot create them).</summary>
    public bool CanToggle => !IsHub && !IsNotDeployed;

    public bool IsActive => Phase is AppPhase.Running or AppPhase.Starting or AppPhase.Degraded;

    public string StatusText =>
        BusyText
        ?? (!IsKnown
            ? string.Empty
            : Phase switch
            {
                AppPhase.NotDeployed => "Not deployed yet",
                AppPhase.Stopped => "Stopped",
                AppPhase.Starting => "Startingâ€¦",
                AppPhase.Running => "Running",
                AppPhase.Degraded => "Needs attention",
                _ => string.Empty,
            });

    /// <summary>
    /// Shows what Docker reports. Does not touch the switches. While Docker is off nothing can be
    /// known about deployment (the container list is empty), so every card simply reads "Stopped";
    /// a missing deployment shows up once Docker is running.
    /// </summary>
    public void ApplyObserved(AppRuntimeState state, bool dockerUp)
    {
        IsKnown = true;
        Phase = dockerUp ? state.Phase : AppPhase.Stopped;
        Problems = dockerUp ? string.Join(" Â· ", state.Problems) : string.Empty;
        OnPropertyChanged(nameof(IsNotDeployed));
        OnPropertyChanged(nameof(CanToggle));
    }

    /// <summary>Moves the switches without raising <see cref="UserChangedSwitches"/>.</summary>
    public void SetSwitches(bool running, bool monitoring)
    {
        _suppressUserChange = true;
        try
        {
            IsRunning = running;
            IsMonitoring = monitoring;
        }
        finally
        {
            _suppressUserChange = false;
        }
    }

    partial void OnIsRunningChanged(bool value) => RaiseUserChange();

    partial void OnIsMonitoringChanged(bool value) => RaiseUserChange();

    private void RaiseUserChange()
    {
        if (!_suppressUserChange)
        {
            UserChangedSwitches?.Invoke(this, EventArgs.Empty);
        }
    }
}
