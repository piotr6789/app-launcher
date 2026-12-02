# ADR-0003: Declarative reconciler

Status: accepted

## Context

The user flips two switches per app (Running, Monitoring). Docker and the monitoring hub must follow
automatically, including starting Docker for the first app and stopping it after the last one.
Deploys from the apps' own runners, a Docker restart policy or a crash can change the world behind
the launcher's back.

## Decision

The launcher is **declarative**. It keeps a `DesiredState` (the switches) and never remembers what
it "did". A `Reconciler` repeats *observe, plan, execute* until the plan is empty.

```
Docker needed = any(Running) OR any(Monitoring)
Hub needed    = any(Monitoring)
App services  = running iff Running
Monitoring sidecars (role "monitoring") = running iff Monitoring
```

- **Planner** (`ReconcilePlanner`) is a pure function of catalog, desired and observed state. Step
  order: start Docker, stop what must not run, start the hub, start apps, stop Docker. Tests cover
  all 16 switch combinations from 4 different starting worlds.
- **Several passes** (max 3). Starting Docker can bring containers back through `restart:
  unless-stopped`; the next pass stops them. A failed step is retried by the next pass for free.
- **Failure policy.** If Docker cannot start, the run aborts. Other failed steps do not block
  independent steps. Docker is never stopped after a failed stop step. There is no automatic
  rollback of the desired state: the result lists the failures and the UI shows them and resets the
  switch, so the user sees what happened.
- **Safety.** Docker is not stopped while containers that belong to no launcher app are running
  (reported as a note), and a service without a container (never deployed) is reported, not started.
- **Concurrency.** `ReconcilerService` serializes runs and coalesces requests: while a run is
  active only the latest requested state is kept, so rapid toggling causes one follow-up run.
- **Progress.** Every step reports `Started`, `Succeeded` or `Failed` for the loaders in the UI.

## Consequences

`IDockerDesktop` (start/stop Docker and wait for the engine) is the only missing piece and is
implemented in stage 3; the reconciler is fully tested against an in-memory fake world until then.
