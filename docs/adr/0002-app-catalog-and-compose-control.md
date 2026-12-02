# ADR-0002: App catalog and compose control

Status: accepted

## Context

The launcher controls apps that live in their own repositories and are deployed by their own
self-hosted runners (build, health-gated swap, image cleanup). It must never fight those pipelines.

## Decision

- **Catalog.** A JSON file (`catalog/apps.default.json` ships the defaults) lists each app's compose
  project, compose file, production-folder variable and services. Each service has a role: `app`
  (controlled by the Running switch) or `monitoring` (a metrics sidecar, controlled by the Monitoring
  switch). `{root}` expands to the projects folder. Validation reports every problem at once.
- **Control.** The launcher uses `docker compose -p PROJECT -f FILE start|stop [services]` on
  existing containers. It never builds, recreates or removes anything, so the image stays whatever
  the app's own pipeline deployed. The production folder is passed through the app's environment
  variable (and `--env-file` for the hub); `.env` is never read.
- **Observation.** The Docker Engine API (named pipe) provides the container list and an event
  stream. App state is a pure function of the catalog entry and the observed containers
  (`AppStateCalculator`), which makes it trivially testable.
- **Testability.** Process execution and the engine sit behind interfaces in `AppLauncher.Core`;
  implementations live in `AppLauncher.Docker`. Integration tests use a throw-away busybox compose
  project and skip themselves when Docker is unavailable.

## Consequences

An app that was never deployed (no containers) has phase `NotDeployed`; the launcher reports it but
cannot start it, which is the job of that app's deploy pipeline.