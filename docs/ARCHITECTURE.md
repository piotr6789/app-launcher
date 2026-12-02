# Architecture

A tour of how AppLauncher turns two switches per app into Docker operations. Decisions and their
reasons are recorded as ADRs in [`adr`](adr); this page shows how the pieces fit.

## Layers

| Project | Responsibility | Depends on |
|---|---|---|
| `AppLauncher.Core` | Catalog, `AppStateCalculator`, `ReconcilePlanner`, `Reconciler`, scrape-target store | nothing |
| `AppLauncher.Docker` | Docker Engine client, `docker compose` and CLI runner, Docker Desktop control, Win32 windows | Core |
| `AppLauncher.Presentation` | `MainViewModel`, card view models, observation loop, drift correction | Core |
| `AppLauncher.App` | Avalonia views, theme, tray, single instance, composition root | all of the above |

Keeping `Core` free of UI and Docker is what makes the decision logic testable in memory: the tests use
one `FakeWorld` that plays the Docker Engine, `docker compose` and Docker Desktop at once.

## From a switch to a container

```mermaid
sequenceDiagram
    participant User
    participant VM as MainViewModel
    participant R as Reconciler
    participant P as ReconcilePlanner
    participant W as Docker / files
    User->>VM: flips Offers "Running"
    VM->>R: ReconcileAsync(desired state)
    loop at most 3 passes
        R->>W: observe containers, registered targets
        R->>P: Plan(catalog, desired, observed)
        P-->>R: ordered steps (empty = done)
        R->>W: start Docker, compose start ...
        R-->>VM: progress (step, state)
    end
    R-->>VM: result (succeeded or failures)
    VM->>W: observe again
    VM-->>User: cards, loader, notices
```

Several passes exist because starting Docker can bring containers back through their restart policy and
because a failed step is retried. A switch that did not take effect snaps back, so the window never shows
a state that is not true.

## Plan order

```mermaid
flowchart LR
    T["1. Sync scrape targets<br/>(files, no Docker)"] --> SD["2. Start Docker<br/>(if needed)"]
    SD --> ST["3. Stop what must not run"]
    ST --> H["4. Start the hub<br/>(if any Monitoring)"]
    H --> A["5. Start apps and sidecars"]
    A --> E["6. Stop Docker<br/>(if nothing is needed)"]
```

Failure policy: a failed Docker start aborts the run; a failed stop prevents the Docker shutdown; a failed
target write is reported but blocks nothing. The desired state is never rolled back automatically.

## Observation

The window learns about reality from Docker events plus a 5 s poll. At startup it adopts what is already
running instead of changing it: an app counts as running when its services run, and as monitored when its
sidecars run, or when the hub runs and its scrape target is registered. With Docker off the cards show
"Stopped" and stay switchable. Drift (a deploy that starts an app that is switched off) is corrected after
a short settle time, only while Docker runs and with a cooldown after failures.

## Deployment

```mermaid
flowchart LR
    M["merge to main"] --> RUN["self-hosted runner<br/>(user session)"]
    RUN --> B["build + test"]
    B --> PUB["publish to versions/&lt;sha&gt;"]
    PUB --> SW["swap 'current' junction,<br/>restart via scheduled task"]
    SW --> OK{"alive after 10 s?"}
    OK -- yes --> PR["prune old versions"]
    OK -- no --> RB["restore previous version,<br/>fail the job"]
```

Updating the launcher never touches Docker: the containers keep running and the new launcher adopts them.
