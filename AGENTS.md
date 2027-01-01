# Deltempo — agent instructions

## CodeGraph first

- Use `codegraph_codegraph_explore` (MCP) or `codegraph explore "<names or question>"` (CLI) for structure questions: locating code and symbols, call paths, and blast radius before editing.
- After editing source, run `codegraph sync`.
- If there is no `.codegraph/` directory, skip CodeGraph and read the source directly.

## Build output (ALWAYS)

- ALWAYS build the app to its default output under the src folder (`src\Deltempo.App.Wpf\bin\Release\net11.0-windows\Deltempo.exe`).
- NEVER redirect app builds to alternate output folders inside the project (no `build\latest\`, no custom `OutDir`/`BaseOutputPath` copies in the project root) — and delete any such copy if one exists.
- If the running app locks its output files, close the app first instead of building elsewhere in the project.

## Non-negotiables

- **Safety is a denylist, never a whitelist.** `ProtectionPolicy` refuses known-bad locations; changes add refusals, never exceptions. Recursive deletes must ask `ProtectionPolicy.TryGetProtectedDescendant` first.
- **Version lives only in `Directory.Build.props`.** Project files must not override `Version`, `FileVersion`, or `AssemblyVersion`.
- **The published test count must agree everywhere it appears** (README badge and prose, its 8 translations, `SECURITY.md`, `docs/ai-catalog.json`, `docs/.well-known/ai-catalog.json`, `docs/llms.txt`, `docs/llms-full.txt`, `docs/index.html`, changelog current card). `DocumentationConsistencyTests` fails the build when they drift — bump all claims together.
- **`docs/` is published to the site.** Keep notes, drafts, and scratch outside the repository (temp directory), never in `docs/` or tracked paths.
- **Gitignore hygiene before every commit and push.** Run `scripts/check_gitignore_hygiene.js`; never bypass it with `--no-verify`. If it blocks, fix `.gitignore` or remove the files.
- Do not commit or push anything unless the user asks for it.

## Gates

```powershell
dotnet build deltempo.sln -c Release
dotnet format deltempo.sln --verify-no-changes --no-restore
dotnet build tests\Deltempo.Tests\Deltempo.Tests.csproj -c Release
tests\Deltempo.Tests\bin\Release\net11.0-windows\Deltempo.Tests.exe --filter "Category!=Benchmark&Category!=FuzzDeep"
```

The suite runs as an executable (xunit.v3 / Microsoft.Testing.Platform) — `dotnet test` does not work on the .NET 11 SDK for this repo.
