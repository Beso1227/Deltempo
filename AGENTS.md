# Deltempo — agent instructions

## Read this first

`PROJECT_MAP.md` (repository root) is the map: the four projects, the seven layers,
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
- **Gitignore hygiene before every commit and push.** The pre-commit hook runs
  `scripts/check_gitignore_hygiene.js`: staged files matching junk patterns
  (build output, logs, keys, binaries, temp detritus — the list lives in that
  script) block the commit, and untracked junk that is not yet gitignored
  prints a warning naming the `.gitignore` hole. CI re-checks every tracked
  file. Never bypass it with `--no-verify` to smuggle junk past; if it blocks,
  fix `.gitignore` or remove the files. New junk classes get a pattern in the
  script (single source of truth), never an ad-hoc ignore.
- **`docs/` is published to the site.** Keep notes, drafts and scratch outside the
  repository (for example in your temp directory); never put them in `docs/` or in
  tracked paths.
- Do not commit or push anything unless the user asks for it. Do not rewrite
  published history, version numbers or release claims as a side effect of another
  task.
- **Every plan appears in Plannotator.** In plan mode, use `submit_plan` if the
  tool is offered; otherwise call the `plannotator` tool with `action: "last"`
  after presenting the plan. For a plan saved to a file, use `action: "annotate"`
  with that path. End the turn after opening and wait for the reviewer's feedback.

<!-- lean-ctx -->
## lean-ctx

lean-ctx is active — the MCP tools replace native equivalents.
Full rules: LEAN-CTX.md (open on demand — do not auto-load).
<!-- /lean-ctx -->
