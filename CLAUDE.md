# CLAUDE.md

Desktop control center (.NET 10 + Avalonia) that starts and stops the owner's Dockerised apps
and their monitoring, and starts or stops Docker itself on demand.

## Rules
- Git identity: `piotr6789` (local config). No `Co-Authored-By` lines in commits.
- Work on branches, open PRs, small commits whose messages explain what they bring (conventional
  commits: `feat:`, `fix:`, `docs:`, `ci:`, `chore:`).
- Tests are mandatory for the core and reconciler. `dotnet build` must have zero warnings.
- Never read or print any app's `.env`. Pass its path to `docker compose` only.
- Sibling projects live in `C:\projekty` (my-invoices, my-offers-agent-ai, my-portfolio, my-monitoring). Editing them
  is allowed when the launcher needs it; do that in their own branches and PRs.

## Commands
- Build: `dotnet build -c Release`
- Test: `dotnet test -c Release`
- Format check: `dotnet format --verify-no-changes`

## Layout
- `src/AppLauncher.Core`: domain, catalog, reconciler (no UI, no Docker dependency)
- `tests/`: xUnit tests
- `docs/`: roadmap, ADRs and `BACKLOG.md` (open work with the reasoning; read it before starting new work)
