# Deltempo — Project Map

Read this before grepping. It is the shortest path from "where does X live" to the
file that owns X, plus the rules that must not be broken while you are there.

Verified against the tracked source at commit `d2d9d13` (2026-11-28), app version
**3.3.0** (release prep; tag pending). This checkout contains only tracked files:
every path and count below is checkable with `git ls-files` and the source itself.

## What this is

Deltempo is a Windows 10/11 cleaner and memory optimizer. It scans registered cache
scopes, classifies every file with a deterministic safety engine, and deletes only
what clears it. One `Core` engine, three front ends: the shipped WPF GUI, a WinUI 3
shell kept in parity with it, and a headless CLI.

## Projects (`deltempo.sln`)

| Project | Path | Kind | Role |
| --- | --- | --- | --- |
| `Deltempo.Core` | `src/Deltempo.Core` | library | Engine: cleaning, scanning, safety, discovery, update, services |
| `WinTempCleaner` (WPF) | `src/Deltempo.App.Wpf` | `WinExe` | **Shipped GUI** — published as `Deltempo.exe` |
| `Deltempo.App.WinUI` | `src/Deltempo.App.WinUI` | `WinExe` | WinUI 3 shell in parity preview |
| `Deltempo.App.WinUI.ViewModels` | `src/Deltempo.App.WinUI.ViewModels` | library | MVVM view models for the WinUI shell |
| `Deltempo.Cli` | `src/Deltempo.Cli` | `Exe` | Headless host — published as `deltempo_cli.exe` |
| `Deltempo.Tests` | `tests/Deltempo.Tests` | test | xunit.v3 suite; references Core + ViewModels |

Dependencies are flat and one-directional: every front end references `Core`, and
only the WinUI shell references `ViewModels`.

## Layers (8)

| Layer | Nodes | What belongs there |
| --- | --- | --- |
| `core-library` | 125 | `src/Deltempo.Core` — platform-agnostic engine |
| `winui-shell` | 63 | `src/Deltempo.App.WinUI` — XAML views, view models, bootstrap |
| `wpf-shell` | 31 | `src/Deltempo.App.Wpf` — shipped GUI, modal views, converters |
| `cli` | 3 | `src/Deltempo.Cli` — command host |
| `ci-automation` | 37 | `.github/`, `scripts/` — workflows, build/test/release tooling |
| `packaging` | 4 | `packaging/` — MSIX manifest, WinGet manifests |
| `documentation` | 18 | README translations, SECURITY, CONTRIBUTING, notices |
| `build-configuration` | 10 | Solution, MSBuild props, package pins, editor config, entry shims |

## Entry points

| Path | Reached from |
| --- | --- |
| `deltempo.cmd`, `deltempo.ps1` | Shims that forward every argument to `deltempo_cli.exe` and preserve its exit code |
| `src/Deltempo.Cli/Program.cs` | The CLI behind both shims |
| `src/Deltempo.App.Wpf/App.xaml.cs` | Shipped GUI startup → `MainWindow.xaml.cs` |
| `src/Deltempo.App.WinUI/App.xaml.cs` | Preview shell startup; `--self-test` runs the CI smoke gate (`ShellDiagnostics.cs`) |
| `.github/workflows/ci.yml` | Required status check **Build, Test & Quality Gate** |

## Invariants

1. **Safety is a denylist, never a whitelist.** `ProtectionPolicy` refuses known-bad
   locations; every change adds a refusal, never an exception. Recursive deletes must
   ask `ProtectionPolicy.TryGetProtectedDescendant` first (`RootLeftoverPurgeService`
   is the caller that proves why: `Directory.Delete(recursive: true)` removes a
   subtree in one syscall, so a per-file check never runs).
2. **Version lives only in `Directory.Build.props`.** `Version`, `FileVersion` and
   `AssemblyVersion` are set there; project files must not override them.
3. **The published test count must agree everywhere.** The number appears in the
   README badge and prose, its 8 translations, `SECURITY.md`, `docs/ai-catalog.json`,
   `docs/llms.txt`, `docs/llms-full.txt`, `docs/index.html` and the changelog's
   *current* card. `DocumentationConsistencyTests` fails the build when any of them
   drift. Bump all current claims together.
4. **Format the solution, not a project.** `dotnet format deltempo.sln
   --verify-no-changes --no-restore` — a per-project run covers a third of the code.
5. **The suite runs as an executable.** xunit.v3 on Microsoft.Testing.Platform cannot
   be driven by `dotnet test` on the .NET 10 SDK: build the test project, then run
   `Deltempo.Tests.exe`.
6. **`docs/` is published to the site.** Internal notes, drafts and agent scratch stay
   outside the repository (for example in your temp directory), never into `docs/` or
   tracked paths.

## Commands

```powershell
dotnet build deltempo.sln -c Release
dotnet format deltempo.sln --verify-no-changes --no-restore
dotnet build tests\Deltempo.Tests\Deltempo.Tests.csproj -c Release
tests\Deltempo.Tests\bin\Release\net10.0-windows\Deltempo.Tests.exe --filter "Category!=Benchmark"
pwsh -ExecutionPolicy Bypass -File scripts\build_release_exe.ps1   # publish\Deltempo.exe + deltempo_cli.exe
```

## Where knowledge lives

| Artifact | Answers |
| --- | --- |
| `PROJECT_MAP.md` | projects, layers, entry points, invariants, gate commands |
| `CONTEXT.md` | canonical domain vocabulary |
| `docs/` | the published site (source, not notes) |

No generated graph, architecture diagram or local memory store is checked in or required.

The site is published from `docs/` to `https://beso1227.github.io/Deltempo/`.
This repository is the only place the site's content exists: the pages, the
icons, `docs/robots.txt` and `docs/sitemap.xml` are all built from here.

GitHub Pages serves the *domain root* of an account from exactly one
repository — the one named after the account — so the bare domain
`beso1227.github.io/` can only be served by `Beso1227/Beso1227.github.io`.
That is a platform limit, not a split of ownership: the host-root repository
holds **two hand-written text files and nothing else** — a home page that
redirects to the project site and declares the icons by absolute URL, and a
`robots.txt` with one `Sitemap:` line. It keeps no copy of the icons, the
pages or the sitemap, so there is nothing that can drift, and nothing here has
to be generated, mirrored or checked for freshness. Their content lives only in
that repository.

The icons are the reason the bare domain still answers at all. A search engine
shows **one favicon per hostname** and finds it by crawling the home page of
that hostname — for this domain, the bare domain. While the host-root
repository was missing (2026-11-10 to 2026-11-11) the bare domain answered 404,
so there was no live page to re-read and the engine kept serving the icon it
had cached before the rebrand.

If the project ever takes its own domain, the arrangement changes: a `CNAME` in
`docs/` makes this repository serve the domain root, `docs/robots.txt` becomes
the root policy, and the canonical URLs should follow the new domain.

## Querying

Use `grep`/`glob` and read the source. `PROJECT_MAP.md` gives the layer map and
`CONTEXT.md` defines domain terms. No generated graph, diagram or local memory
store exists in this checkout, so there is no artifact to refresh or rebuild.
