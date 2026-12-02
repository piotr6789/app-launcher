namespace AppLauncher.Presentation;

public sealed record MainViewModelOptions
{
    /// <summary>Fallback refresh when no Docker event arrives.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Events arriving within this window cause a single refresh.</summary>
    public TimeSpan EventDebounce { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Bring the world back to the user's switches when something else changed it (a deploy that
    /// started an app that is switched off, a crash, a manual docker command).
    /// </summary>
    public bool AutoCorrectDrift { get; init; } = true;

    /// <summary>A drift is only corrected this long after the last reconcile, so events still in flight do not trigger it.</summary>
    public TimeSpan DriftSettle { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>After a failed reconcile, drift is not corrected again for this long (no retry storms).</summary>
    public TimeSpan DriftCooldown { get; init; } = TimeSpan.FromMinutes(1);
}
