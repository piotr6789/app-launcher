# ADR-0004: Docker Desktop control

Status: accepted (live validation pending, see below)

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
  Failures here are ignored: cosmetics must never fail a start.
- **Memory.** After stopping, `wsl --shutdown` can hand the VM memory back at once. It is off by
  default (`ShutdownWsl`) because it also stops other WSL distributions; the live measurement below
  decides whether it is worth enabling.
- A missing or failing CLI becomes a `DockerDesktopException` with the CLI's own message.

## Live validation

`DockerDesktopLiveTests` stops and starts the real Docker Desktop. It is skipped unless
`APPLAUNCHER_LIVE_DOCKER_DESKTOP=1`, because it interrupts every running container for about a minute.

## Consequences

Closing the launcher window, tray behaviour and what happens to Docker when the launcher exits are
user-interface concerns and belong to stage 4.
