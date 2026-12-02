# AppLauncher

**A desktop control center that replaces manual Docker use: one switch per app, and Docker itself starts and stops on demand.**

Every self-hosted app I run lives in Docker. AppLauncher turns that into a calm, Mac-like window:
flip an app on and the right containers (and Docker, if it is not running) come up; flip monitoring
on and the shared observability stack starts with just that app's metrics; switch everything off and
Docker shuts down too. I never start Docker by hand any more.

[![CI](https://github.com/piotr6789/app-launcher/actions/workflows/ci.yml/badge.svg)](https://github.com/piotr6789/app-launcher/actions/workflows/ci.yml)
[![Deploy](https://github.com/piotr6789/app-launcher/actions/workflows/deploy.yml/badge.svg)](https://github.com/piotr6789/app-launcher/actions/workflows/deploy.yml)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Avalonia](https://img.shields.io/badge/UI-Avalonia-8B44AC)
![Docker](https://img.shields.io/badge/docker-compose-2496ED?logo=docker&logoColor=white)
![Warnings](https://img.shields.io/badge/warnings-as%20errors-success)
![Status](https://img.shields.io/badge/status-in%20development-orange)

![AppLauncher in action: an app is switched on and Docker starts, monitoring brings up the hub, everything off stops Docker](docs/images/demo.gif)

---

## Why this project exists

Starting Docker Desktop by hand, remembering which compose project belongs to which app and keeping
a monitoring stack running that nobody looks at costs RAM and attention. Three ideas drive the design:

1. **Switches, not commands.** Each app has *Running* and *Monitoring* switches. Everything else is derived.
2. **Declarative control.** The user sets the desired state; a reconciler compares it with what Docker
   reports and executes a plan, so an app that a deploy brings up while it is switched off is corrected.
3. **Nothing idle.** No app and no monitoring on means Docker is off as well.

## Screenshots

Rendered by the headless UI tests, so they are always the real interface.

| | |
|---|---|
| ![Overview, light](docs/images/overview.png) | ![Overview, dark](docs/images/overview-dark.png) |
| ![Loading skeletons](docs/images/loading.png) | ![Starting an app with live progress](docs/images/starting.png) |

## How it works

Per app the user controls two switches. Everything below follows from them:

```
Docker required     = any(Running) OR any(Monitoring)
Monitoring hub      = any(Monitoring)
Prometheus targets  = apps with Monitoring = ON
```

```mermaid
flowchart LR
    U["Switches<br/>(desired state)"] --> P["Planner<br/>(pure function)"]
    D[("Docker<br/>(observed state)")] --> P
    P --> S["Plan: ordered steps"]
    S --> X["Executor<br/>compose start / stop,<br/>Docker Desktop, targets"]
    X --> D
    D -. "events + 5 s poll" .-> UI["Window<br/>(cards, loaders)"]
```

The plan order is fixed and tested: register scrape targets, start Docker, stop what must not run, start
the hub, start the apps, and only then stop Docker if nothing is needed. A few rules keep it safe:

- **Existing containers only.** The launcher runs `docker compose start|stop` on what each app's own deploy
  pipeline created. It never builds or recreates anything, and it never reads an app's `.env`.
- **Docker is not stopped while foreign containers run**, and a failed stop never leads to a Docker shutdown.
- **Starting Docker Desktop is hidden:** `docker desktop start --detach`, window hidden, own readiness polling.
- **Drift is corrected**, but never fights the user over Docker itself.
- **Per-app monitoring:** the hub's Prometheus scrapes an app only while its Monitoring switch is on, so a
  switched-off app is never reported as down (the targets are files the launcher writes, see
  [ADR-0006](docs/adr/0006-launcher-managed-scrape-targets.md)).

## Architecture

```mermaid
flowchart TB
    App["AppLauncher.App<br/>Avalonia views, tray, composition root"] --> Pres["AppLauncher.Presentation<br/>view models, no UI framework"]
    App --> Dock["AppLauncher.Docker<br/>Engine client, CLI runner,<br/>Docker Desktop control"]
    Pres --> Core["AppLauncher.Core<br/>catalog, state calculation,<br/>planner, reconciler"]
    Dock --> Core
```

`Core` has no UI and no Docker dependency, so the decision logic is tested in memory against a fake world.
Architecture decisions are recorded in [`docs/adr`](docs/adr); the longer tour is in
[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## Status

| Stage | Scope | State |
|---|---|---|
| 0. Foundation | Repository, analyzers, CI, templates | Done |
| 1. Core and Docker | Catalog, Docker Engine client, compose runner | Done |
| 2. Reconciler | Desired state, planner, execution with progress, failure policy | Done |
| 3. Docker Desktop lifecycle | Hidden start, readiness, stop when idle (validated live) | Done |
| 4. UI | Pastel macOS-style Avalonia app, spring-animated switches, loaders, tray | Done |
| 5. Per-app monitoring | Launcher-managed Prometheus targets, sidecars, hub on demand | Done |
| 6. CI/CD | Self-hosted runner installs every merge to `main` | Done |
| 7. Portfolio polish | README, diagrams, screenshots, animation | Done |
| 8. Hardening | Desktop shortcut and icon, diagnostics log, second start shows the window (no autostart by choice) | Done |

Full roadmap: [`docs/ROADMAP.md`](docs/ROADMAP.md).

## Run it

```powershell
dotnet build -c Release
dotnet run --project src/AppLauncher.App -c Release
```

Requires the .NET 10 SDK (pinned in `global.json`) and Docker Desktop. The apps are described in
[`catalog/apps.default.json`](catalog/apps.default.json): repository, compose file and project, the services
that belong to the app and to its monitoring, the production folder that is handed to compose through an
environment variable, and the metrics address. A different catalog or projects folder goes into
`%LOCALAPPDATA%\AppLauncher\settings.json`.

Once installed by the pipeline, open it from the **App Launcher** shortcut (desktop or Start menu). Closing the
window hides it to the tray; **Quit** leaves Docker as it is. A log per day is kept in
`%LOCALAPPDATA%\AppLauncher\logs` (tray menu: Open log folder).

## Quality

- **Tests** on every layer: planner and reconciler against an in-memory Docker (every combination of the
  switches), view models, real Docker integration tests that skip themselves when Docker is absent, and
  headless UI tests that render the real window and click its switches.
- **Strict build:** nullable enabled, analyzers at `latest-recommended`, **warnings are errors**, formatting
  verified in CI (`dotnet format --verify-no-changes`).
- **Delivery:** pull requests are built and tested on GitHub-hosted runners; a merge to `main` is built, tested,
  published, swapped in and restarted on the owner's PC by a self-hosted runner, with a start check and
  automatic rollback and only the last builds kept
  ([ADR-0007](docs/adr/0007-deployment.md)).

```powershell
dotnet test -c Release
dotnet format --verify-no-changes
```

Set `APPLAUNCHER_SCREENSHOTS=<folder>` while running the UI tests to refresh the images and the animation
in `docs/images`.

## Repository layout

```
src/
  AppLauncher.Core/           catalog, state calculation, planner, reconciler (no UI, no Docker)
  AppLauncher.Docker/         Docker Engine client, compose/CLI runner, Docker Desktop control
  AppLauncher.Presentation/   view models and the observation loop
  AppLauncher.App/            Avalonia app: theme, views, tray, composition root
tests/                        one test project per layer
catalog/apps.default.json     the apps the launcher controls
scripts/deploy.ps1            install, swap, restart, verify, prune
docs/                         roadmap, architecture, ADRs, images
```

## License

[MIT](LICENSE)
