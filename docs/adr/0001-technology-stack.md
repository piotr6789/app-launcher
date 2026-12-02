# ADR-0001: Technology stack

Status: accepted

## Context

AppLauncher is a Windows desktop control center that replaces manual Docker use. It needs a
modern .NET UI with a custom macOS-like look, very smooth animations, and a testable core.

## Decision

- **.NET 10 (LTS)**, C# with nullable reference types and warnings as errors.
- **Avalonia UI** for the interface: full control over templates and styling (rounded pastel cards,
  spring animations, Mica/Acrylic), headless UI tests, plain `dotnet publish` output that a
  self-hosted runner can swap without MSIX packaging. WinUI 3 was rejected: harder to restyle
  towards macOS and more awkward to deploy from a runner.
- **MVVM** with CommunityToolkit.Mvvm and Microsoft.Extensions.Hosting for DI.
- **Docker.DotNet** for state and events over the named pipe, **CliWrap** for `docker compose`.
- **xUnit** for tests; the core has no UI or Docker dependency so the reconciler is tested on fakes.
- Toggling an app uses `docker compose stop/start` on existing containers: the image is delivered by
  that app's own deploy pipeline, the launcher never rebuilds.

## Consequences

The launcher depends on each app's compose project name and production folder, kept in an app
catalog. `.env` files are never read, only passed by path to `docker compose`.
