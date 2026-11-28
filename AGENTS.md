# Deltempo — agent instructions

## Read this first

`PROJECT_MAP.md` (repository root) is the map: the six projects, the eight layers,
the entry points, the invariants that must not be broken, and the gate commands.
Read it before your first grep.

## Structural questions: read the source

This checkout contains only tracked source. There is no generated knowledge graph,
architecture HTML or local memory store to query, so do not rely on one.

| Question | Use |
| --- | --- |
| Where is X, what is in file Y, which layer owns it | `grep`/`glob`, then the layer table in `PROJECT_MAP.md` |
| What does this symbol/file connect to | `grep` for the symbol and read the connected files |
| What a domain word means here | `CONTEXT.md` |

`PROJECT_MAP.md` names the projects, layers, entry points and invariants. For anything
else, read the file you are about to edit.

## Non-negotiables

- **Never weaken the safety layer.** `ProtectionPolicy` is a denylist: every change
  adds a refusal, never an exception. Recursive deletes consult
  `TryGetProtectedDescendant` first.
- **Bump the published test count everywhere at once** (README badge + prose, its 8
  translations, `SECURITY.md`, `docs/ai-catalog.json`, `docs/llms.txt`,
  `docs/llms-full.txt`, `docs/index.html`, changelog current card).
  `DocumentationConsistencyTests` fails on any drift.
- **Gate order:** `dotnet build deltempo.sln -c Release` → `dotnet format
  deltempo.sln --verify-no-changes --no-restore` → build the test project and run
  `Deltempo.Tests.exe` (never `dotnet test`).
- **`docs/` is published to the site.** Keep notes, drafts and scratch outside the
  repository (for example in your temp directory); never put them in `docs/` or in
  tracked paths.
- Do not commit or push anything unless the user asks for it. Do not rewrite
  published history, version numbers or release claims as a side effect of another
  task.
