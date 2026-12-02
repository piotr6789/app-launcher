# Backlog

Open work after stage 8. Everything on the roadmap (stages 0-8) is done; this file is what is left,
written so that a later session knows what the problem is, what to do and what it costs. Pick an item
only when the owner asks for it. Decisions already taken are in [`adr`](adr).

| # | Item | Size | State |
|---|---|---|---|
| 1 | `ensure docker` in the apps' deploy workflows (with a deploy lock) | medium, 4 repositories | Proposed, deliberately postponed |
| 2 | Publishing the repository | small, owner-driven | Owner will do it |
| 3 | Memory use of the launcher | small to medium | Measured, not optimised |
| 4 | Smaller known limits | small each | Documented |

---

## 1. `ensure docker` in the apps' deploy workflows

### The problem

The launcher's whole point is that Docker is **off** when no app and no monitoring is switched on.
But the apps are deployed by their own pipelines (a self-hosted runner on the owner's PC, started by a
merge to `main`). A deploy runs `docker compose build` and `up`, so **when Docker is off the deploy
fails** and the change is not rolled out. Today the owner's workaround is: switch the app on in the
launcher, then re-run the failed deploy (Actions > Re-run, or `workflow_dispatch`).

### What the fix would give

A merge to `main` always deploys, even with Docker stopped, and afterwards everything returns to what
the switches say (app stopped, Docker stopped if nothing else is needed).

### Why a naive version is harmful (read this before touching anything)

A step that only starts Docker is **not enough**, and can make things worse:

1. The deploy brings the app up (`docker compose up -d`). If the app's *Running* switch is off, the
   launcher sees drift and corrects it: `MainViewModel.CorrectDriftAsync` stops the app again.
   Correction fires once the last reconcile is older than `DriftSettle` (3 s) and no run is pending;
   after a failed run it backs off for `DriftCooldown` (1 min). Docker events trigger it immediately.
2. The deploy waits for the container to become healthy. my-invoices: `scripts/deploy.py` uses
   `up -d --wait --wait-timeout 120` and rolls back (`roll_back`) when that fails. my-monitoring's
   workflow uses `up -d --force-recreate --wait`. If the launcher stops the container during that
   wait, the health gate fails and **the deploy rolls back a good change** (my-invoices) or fails
   (my-monitoring).
3. The same drift correction would also stop Docker itself when it believes nothing is needed.

So the launcher must be told "a deploy is in progress, do not correct" for the duration of the deploy.

### Proposed design

**A. A deploy lock** (new, in the apps' workflows):
- The workflow's first step creates `<app production folder>\.launcher-deploy.lock` containing an ISO
  timestamp. The production folders are the ones in the catalog (`homePath`: `my-invoices-prod`,
  `my-offers-agent-prod`, `my-monitoring-prod`). Create only this file; **never read or print any
  `.env`** (rule in `CLAUDE.md`).
- A final step with `if: always()` deletes it, so a failed or cancelled deploy releases it too.
- The launcher treats a lock as **stale after 30 minutes** (the workflows of this repository and of my-monitoring have `timeout-minutes: 20`; check the other two),
  so a crashed runner cannot switch drift correction off forever.

**B. Launcher side** (this repository, `AppLauncher.Core` + `AppLauncher.Presentation`):
- A port in Core (for example `IDeployLocks.IsDeployInProgress()`), a file implementation that checks
  the catalog's `homePath` folders for fresh lock files, injected into `MainViewModel` next to
  `IMonitoringTargets`.
- `CorrectDriftAsync` returns early while any fresh lock exists. It must also not stop Docker then.
  The user's own switch changes keep working (they go through `StartApplyAsync`, not drift correction).
- When the last lock disappears, run one reconcile so the world converges to the switches (the next
  5 s poll can do this: drift correction simply resumes, no special code needed beyond the check).
- Tests (Core/Presentation, with the in-memory `FakeWorld`): lock present means no stop of an
  unexpectedly running app; lock stale means correction resumes; lock removed means correction
  resumes; user toggles during a lock still apply.

**C. `ensure docker` step** (in each app workflow, after creating the lock):
- Start Docker Desktop hidden and wait until the engine answers, like the launcher does:
  `docker desktop start --detach`, then poll `docker info` (up to ~3 min), do nothing if it already
  answers. The launcher's own logic is in `AppLauncher.Docker/Desktop/DockerDesktopController.cs`
  (window hiding, WSL handling) and is the reference.
- Prefer one shared script over three copies. Options: (a) `scripts/ensure-docker.ps1` here, copied by
  `deploy.ps1` into `%LOCALAPPDATA%\AppLauncher\current\` so workflows call a stable path; (b) a
  `--ensure-docker` command line mode of `AppLauncher.exe` (reuses the C# controller, but starts a
  second process of a single-instance app: needs care). Option (a) is simpler.
- Do **not** stop Docker at the end of the deploy: the launcher does that when it converges.

**D. Pipelines to change** (each in its own branch and PR, as in `CLAUDE.md`):
- `C:\projekty\my-invoices` (`.github/workflows/deploy.yml`, deploys through `scripts/deploy.py`)
- `C:\projekty\my-offers-agent-ai` (`.github/workflows/deploy.yml`; not inspected in detail yet: read
  it first, its compose file has three services that all use `build: .`)
- `C:\projekty\my-monitoring` (`.github/workflows/deploy.yml`; also: its owner rules say to merge
  only on green CI and to check `gh run list --workflow Deploy`)

### Consequences to accept

- **Every merge into those three repositories triggers a real deploy on the owner's PC** (this already
  happens today); each of the three PRs will therefore deploy itself when merged. Watch each run.
- After a deploy with the app switched off, the app is **built and replaced but stopped**. This is
  right: the launcher only runs `docker compose start|stop` on existing containers (never builds or
  recreates), so the next *Running* switch starts exactly the version that was deployed.
- During the deploy the owner may see Docker Desktop start and, a while later, stop again.
- The lock is a new contract between the launcher and three pipelines. Change the file name, the
  stale limit or the folder in one place only if all four repositories are updated together.
- If Docker fails to start in the step, the deploy fails early with a clear message instead of a
  confusing compose error. Keep the failure visible; do not swallow it.

### Recommendation (the owner's decision, not yet taken)

Do **not** build this pre-emptively. It touches three working pipelines, and the workaround is
cheap. Build it when a deploy has actually failed because Docker was off, or when the owner asks.
If asked, order of work: B (launcher, with tests, own PR) -> C script -> one app workflow
(my-monitoring first, it is the least critical) -> verify end to end with Docker switched off ->
the other two.

### How to verify end to end

1. Switch everything off in the launcher (Docker stops). Check `docker info` fails.
2. Merge a trivial change into the chosen app repository.
3. Watch the run: Docker starts, the deploy goes green, the health gate passes, the app is **not**
   rolled back.
4. Afterwards the launcher shows the app *Stopped*, Docker stops by itself, and switching the app on
   starts the new version.
5. Repeat with the lock left behind (simulate a crash): after 30 minutes drift correction resumes.

---

## 2. Publishing the repository

The owner will make `piotr6789/app-launcher` public themself. Before that a history audit is
advisable: look for work e-mail addresses, company names, hostnames and absolute paths in commits and
files (`git log --all`, grep). During development nothing like that was knowingly committed, the git
identity of this repo is `piotr6789`, and `.env` files are never read, but **no full audit was done**.
Making the repository public also makes branch protection available (it was unavailable on the
private free plan: HTTP 403), and the pipeline must keep running only on the owner's own pushes.
Right after the visibility flip run `scripts/harden-repo.ps1`: approval for every outside contributor's
workflow, read-only default token, secret scanning with push protection, Dependabot alerts and a
`protect-main` ruleset. The self-hosted runner must never run pull request code: `WorkflowSafetyTests`
fails the build if a workflow using it gets a `pull_request`-like trigger, and `deploy.yml` is limited to
`main`. Keep the runner under a normal (non-admin) Windows account.

## 3. Memory use of the launcher

Measured on the installed build while idle with a window open: about 183 MB working set and 139 MB
private bytes. That is a lot for what it does. Not investigated. Likely causes to check first:
Avalonia with the Skia backend and the Inter font, Mica/blur, the Docker.DotNet client and the
CliWrap process helpers, and the hidden-to-tray window keeping its visual tree alive. Ideas: measure
with the window hidden vs shown, try releasing the window on hide, check for event handlers or the
5 s poll allocating. Measure before and after, keep the numbers in the PR.

## 4. Smaller known limits

- **Logs are not per app.** Alloy collects the logs of every container that carries the
  `monitoring.logs` label while the hub runs; only metrics follow the per-app Monitoring switch
  ([ADR-0006](adr/0006-launcher-managed-scrape-targets.md)).
- **Custom metrics path.** The launcher writes the scrape target without `__metrics_path__`, so a
  monitored app must serve `/metrics`.
- **No autostart, by the owner's choice** ([ADR-0008](adr/0008-hardening.md)): after a reboot the
  launcher is not running until opened from the desktop shortcut. The scheduled task `AppLauncher`
  intentionally has no trigger.
- **Dashboard gap after deploy of the hub.** Until the launcher registers an app's target (or a file is
  dropped into `my-monitoring-prod\targets`), the hub does not scrape it.
- **Deploy needs a logged-on user.** The launcher is restarted by a scheduled task in the user
  session; with nobody logged on the deploy fails its start check and rolls back
  ([ADR-0007](adr/0007-deployment.md)).
