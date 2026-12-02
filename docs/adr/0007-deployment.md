# ADR-0007: Deployment of the desktop app

Status: accepted (stage 6)

## Context

The other apps are deployed by a self-hosted runner on every push to `main`: build, health-gated
start, old images removed. A desktop app cannot be dockerized, but the same promise holds: merging
to `main` replaces the installed launcher and leaves only a few old builds behind.

## Decision

- Workflow `.github/workflows/deploy.yml` on a self-hosted runner labelled `app-launcher`, started in
  the user session by a Startup shortcut like the runners of the other apps. It never runs for pull
  requests (PRs are checked by `ci.yml` on GitHub-hosted runners).
- Steps: build (warnings are errors), tests, then `scripts/deploy.ps1`.
- Builds are installed side by side in `%LOCALAPPDATA%\AppLauncher\versions\<git sha>`; the junction
  `current` points at the active one. Swapping and rolling back are the same quick operation.
- The launcher is restarted through the scheduled task `AppLauncher` (no trigger yet), which runs in
  the logged-on user's session. Child processes of a runner job would be killed when the job ends.
- A new build must stay alive for 10 s, otherwise the previous version is restored and the job fails.
- Old versions are removed: the newest three deployments (history in `state.json`), always including
  the active and the previous one.
- Stopping the old launcher does not touch Docker: the containers it started keep running and the new
  launcher adopts them at startup (ADR-0005).
- Framework-dependent publish (the machine has the .NET 10 runtime), a few MB per version.

## Consequences

- The deploy fails when the launcher cannot start in the user session (nobody logged on).
- No signing and no installer: the install root is per user, nothing needs administrator rights.