# AppLauncher

**A desktop control center that replaces manual Docker use: one switch per app, and Docker itself starts and stops on demand.**

Every self-hosted app I run lives in Docker. AppLauncher turns that into a calm, Mac-like window:
flip an app on and the right containers (and Docker, if it is not running) come up; flip monitoring
on and only the observability pieces that app needs start with it; switch everything off and Docker
shuts down too.

[![CI](https://github.com/piotr6789/app-launcher/actions/workflows/ci.yml/badge.svg)](https://github.com/piotr6789/app-launcher/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Avalonia](https://img.shields.io/badge/UI-Avalonia-8B44AC)
![Docker](https://img.shields.io/badge/docker-compose-2496ED?logo=docker&logoColor=white)
![Status](https://img.shields.io/badge/status-in%20development-orange)

---

## Why this project exists

Starting Docker Desktop by hand, remembering which compose project belongs to which app and keeping
a monitoring stack running that nobody looks at costs RAM and attention. Three ideas drive the design:

1. **Switches, not commands.** Each app has *Running* and *Monitoring* switches. Everything below is derived.
2. **Declarative control.** The user sets the desired state; a reconciler compares it with Docker and
   executes a plan, so a deploy that brings an app up while it is switched off is corrected.
3. **Nothing idle.** No app and no monitoring on means Docker is off as well.

![Overview](docs/images/overview.png)

<details><summary>Dark theme, loading and in-progress states</summary>

![Dark](docs/images/overview-dark.png)
![Loading](docs/images/loading.png)
![Starting](docs/images/starting.png)

</details>

The images are rendered by the headless UI tests (set APPLAUNCHER_SCREENSHOTS=<folder> to refresh them).

See the [roadmap](docs/ROADMAP.md) for the behaviour rules and the delivery plan.

## Status

In development. Stages 0 (foundation), 1 (catalog, Docker Engine client, compose runner) and 2 (declarative reconciler) and 3 (Docker Desktop start/stop, validated live) are done, and the desktop UI (stage 4) is built; per-app monitoring (stage 5, scrape targets registered by the launcher) is done, and every merge to `main` is built, tested and installed automatically by a self-hosted runner (stage 6); portfolio polish and hardening are next. See the [roadmap](docs/ROADMAP.md).

## Development

```powershell
dotnet build -c Release
dotnet test -c Release
```

Requires the .NET 10 SDK (pinned in `global.json`).

## Deployment

A merge to `main` runs `.github/workflows/deploy.yml` on a self-hosted runner on the owner's PC: build, tests, then
`scripts/deploy.ps1` publishes the build to `%LOCALAPPDATA%\AppLauncher\versions\<sha>`, swaps the `current` junction,
restarts the launcher in the user session, checks that it stays alive (otherwise it restores the previous version) and
removes old versions. Docker and the containers are never touched by an update. See [ADR-0007](docs/adr/0007-deployment.md). Architecture decisions live in [`docs/adr`](docs/adr).

## License

[MIT](LICENSE)
