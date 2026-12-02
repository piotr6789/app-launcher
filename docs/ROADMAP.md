# Roadmap

Status legend: Done / In progress / Planned.

| Stage | Scope | State |
|---|---|---|
| 0. Repository foundation | Git, solution skeleton, analyzers, CI, templates, docs | Done |
| 1. Core and Docker integration | App catalog, Docker Engine client, `docker compose` runner, state and event stream | Done |
| 2. Reconciler | Desired-state model, planning, execution with progress, failure policy, exhaustive tests | Done |
| 3. Docker Desktop lifecycle | Start hidden, readiness detection, stop when idle (tray behaviour moved to stage 4) | Done (validated live) |
| 4. UI and design | Presentation layer, pastel macOS-style Avalonia app: theme, spring-animated switches, skeleton loaders, multi-step progress, tray, headless UI tests | Done |
| 5. Per-app monitoring | Launcher-managed Prometheus targets in `my-monitoring`, metrics sidecars, hub on demand (ADR-0006) | Done (validated live) |
| 6. CI/CD | Self-hosted runner: test, publish, swap installed build, restart in user session, prune old builds (ADR-0007) | Done |
| 7. Portfolio polish | Screenshots, animation, diagrams, final README | Done |
| 8. Hardening | Shortcuts, icon, file diagnostics, show-window on second start (ADR-0008); autostart intentionally left out, self-update is the pipeline | Done |

Open work after stage 8 (for example `ensure docker` in the apps' deploy workflows, with its consequences) is described in [`BACKLOG.md`](BACKLOG.md).

## Behaviour rules (the heart of the project)

Per app the user controls two switches: **Running** and **Monitoring**.

```
Docker required     = any(Running) OR any(Monitoring)
Monitoring hub      = any(Monitoring)
Prometheus targets  = apps with Monitoring = ON
```

- First app switched on starts Docker Desktop (minimized if possible) and waits for the engine.
- Everything off stops the hub and Docker Desktop.
- The launcher is declarative: the user sets the desired state, a reconciler compares it with what
  Docker reports and executes a plan. An app that a deploy brings up while it is switched off is
  stopped again.

## Known risks

| Risk | Mitigation | State |
|---|---|---|
| Docker Desktop window cannot be hidden | Hidden start with window hiding; fallback minimize | Solved (stage 3, validated live) |
| Desired and actual state drift after a runner deploy | Reconcile from Docker events, never from remembered state | Solved (stages 2 and 4) |
| Runner cannot show a GUI | The runner runs in the user session; the launcher is restarted by a scheduled task | Solved (stage 6) |
| An app's deploy runs while Docker is stopped | `ensure docker` step plus a deploy lock so drift correction does not undo the deploy | Open, postponed on purpose: [`BACKLOG.md`](BACKLOG.md) item 1 |
| Cold Docker start takes 30-60 s | Multi-step loaders and skeletons, never a frozen window | Solved (stage 4) |
| Launcher does not start after a reboot | By choice: the owner starts it from the desktop shortcut | Accepted (ADR-0008) |