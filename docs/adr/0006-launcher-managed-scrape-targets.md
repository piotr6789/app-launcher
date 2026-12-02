# ADR-0006: Scrape targets are registered by the launcher

Status: accepted (stage 5)

## Context

The hub's Prometheus used committed target files, one per app. An app that the owner switches off on
purpose was still scraped, so its `AppDown` alert fired every time. The Monitoring switch also had no
effect for apps that expose metrics themselves (MyInvoices has no sidecar).

## Decision

- Monitoring on means: the hub runs, the app's monitoring sidecars run (if any) and its scrape target
  is registered. Off removes the target again.
- The launcher writes `launcher-<app id>.yml` (Prometheus file service discovery) into
  `<hub production folder>/targets`, which the hub mounts read-only as `managed-targets`. The folder
  is outside the repository, so hub redeployments keep it. Written atomically (temp file, rename).
- Only files with the `launcher-` prefix are read or deleted; hand-written targets are never touched.
- Registration is a reconcile step (`SyncTargetsStep`) planned first: it needs no Docker, so stale
  targets are cleaned up even when Docker is off, and Prometheus starts with the right targets.
- A failed target write is reported but never blocks stopping Docker.
- At startup the Monitoring switch is adopted from reality: sidecars running, or hub running and
  target registered. Targets left over while Docker is off are stale and do not count.
- Catalog: per app `metrics` (address, job, app); hub `targetsPath`. Validated by the loader.

## Consequences

- Logs are not per app: Alloy collects the logs of every labelled container while the hub runs.
  Only metrics follow the per-app switch.
- Until the launcher (or a hand-written file) registers an app, the hub does not scrape it.
- The hub change lives in my-monitoring (PR #3, decision 11 there).