# ADR-0004: Docker Desktop control

Status: accepted (validated live on Docker Desktop 4.100, see below)

## Context

The reconciler needs `IDockerDesktop`: start Docker when the first app is switched on and stop it
after the last one, ideally without a window popping up.

## Decision

- Use Docker Desktop's own CLI plugin: `docker desktop start --detach` and
  `docker desktop stop --timeout N` (available since Docker Desktop 4.37, present in 4.100 here).
  Launching `Docker Desktop.exe` directly was rejected: no stop counterpart, no status.
- The launcher does its own waiting: after `start --detach` it polls the engine (named pipe ping)
  until it answers; after `stop` it polls until it no longer answers. The reconciler can therefore
  rely on "returned means done". Waits are bounded (3 min start, 2 min stop) and fail with a
  message that says what to check.
- Both operations are idempotent: starting when the engine answers, or stopping when it does not,
  runs no command.
- **Window.** While waiting, the controller hides the dashboard (`DockerWindowMode.Hide`, default),
  minimizes it, or leaves it. Only top-level visible windows titled exactly "Docker Desktop" that
  belong to Docker Desktop's own processes are touched; it stays reachable from the tray icon.
  Failures here are ignored: cosmetics must never fail a start. Titles seen on the real thing are
  "Dashboard - Docker Desktop" and "Containers - Docker Desktop", so a title matches when it is
  "Docker Desktop" or ends with " - Docker Desktop". The mode is also re-applied for a grace period
  (10 s) after the engine is ready, because the dashboard can open late.
- **Memory.** After stopping, `wsl --shutdown` hands the VM memory back at once. It is on by default
  (`ShutdownWsl`) but runs only when `wsl --list --running --quiet` shows nothing except
  `docker-desktop*`; any other running distribution, a failing listing or any doubt means no shutdown.
- A missing or failing CLI becomes a `DockerDesktopException` with the CLI's own message.

## Live validation

`DockerDesktopLiveTests` stops and starts the real Docker Desktop and asserts that no dashboard window
is left visible. It is skipped unless `APPLAUNCHER_LIVE_DOCKER_DESKTOP=1`, because it interrupts every
running container for about a minute. Two round trips on 2026-12-02 (8 containers, 1 minute each):

| Observation | Result |
|---|---|
| `docker desktop start --detach` while Docker is fully stopped | Works |
| Stop (engine gone) | about 15 s |
| Start until the engine answers | about 40 s; containers with `restart: unless-stopped` are back about 27-37 s after that |
| Dashboard window, first run (exact title match) | Stayed visible: the real titles carry a page prefix. Found only by the live test |
| Dashboard window, after the fix | Visible for about one sample (1.5 s), then hidden for the rest of the start |
| VM memory after stop, no WSL shutdown | about 1 GB lingers and decays slowly (1746 to about 1040 MB after 20 s) |
| VM memory after stop with `wsl --shutdown` | 0 MB about 15 s after the stop |
| VM memory with everything running | about 3 GB (was 1.7 GB with the dashboard open and 8 idle containers before) |
## Consequences

Closing the launcher window, tray behaviour and what happens to Docker when the launcher exits are
user-interface concerns and belong to stage 4.
