# ADR-0005: Presentation layer

Status: accepted

## Context

The window must stay fluid while Docker starts (30-60 s), reflect what Docker really does (also when
a deploy or a crash changes it) and never fight the user.

## Decision

- **View models live in `AppLauncher.Presentation`**, a plain .NET library with no Avalonia reference.
  The whole behaviour of the window is therefore unit-tested on the real reconciler and the in-memory
  fake Docker. The Avalonia project only contains views, styles and the composition root.
- **Switches are the desired state.** A card's *Running* and *Monitoring* switches are set by the user
  and handed to the reconciler. Docker is only observed (events plus a 5 s poll as safety net); it never
  moves a switch, except on the very first observation (the switches adopt what is running) and after a
  failed run (they snap back to the truth, with an error notice).
- **Progress.** Each reconcile step becomes per-card "Starting…/Stopping…" text, the Docker pill
  (starting, on, stopping, off), a progress text and a 0 to 1 value; the view animates between values.
- **Cold start.** While Docker is off nothing can be known about deployment (the container list is
  empty), so cards read "Stopped" and stay switchable. A missing deployment shows up once Docker runs.
- **Drift correction** brings services back in line with the switches when something else changed them
  (the app's own deploy starting a switched-off app, a crash). It waits 3 s after the last reconcile, runs
  only while Docker is running, acts only on app and hub services (never on Docker itself, so closing or
  opening Docker Desktop by hand is respected) and backs off for one minute after a failure.
- **Threading.** Everything that touches bindable state goes through `IUiDispatcher`; tests run inline.

## Consequences

Two decisions found by tests rather than by thought: the cold-start rule above (the first draft
disabled every switch while Docker was off) and "never touch Docker itself on drift" (the first draft
stopped Docker right after launch when nothing was running).
