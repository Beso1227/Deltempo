# Deltempo — agent instructions

## Read this first

- `PROJECT_MAP.md` — the map: projects, layers, entry points, invariants, gate commands, and the change-impact table. Read it before your first grep.
- `CONTEXT.md` — canonical domain vocabulary.
- `codegraph_codegraph_explore` (MCP) — first stop for structural questions: locate code, symbols, call paths, blast radius. After editing source, run `codegraph sync` (CLI is in the opencode config). If CodeGraph is unavailable, grep/glob and read the source.

## Routing

| Question | Use |
| --- | --- |
| Where is X, what is in file Y, what connects to it, what breaks if I change it | `codegraph_codegraph_explore` |
| Which project/layer owns X, entry points, gate commands, invariants | `PROJECT_MAP.md` |
| What does a domain word mean here | `CONTEXT.md` |
| Will my staged files pass the commit hook | `scripts/check_gitignore_hygiene.js` |

For anything else, read the file you are about to edit.

## Non-negotiables

- **Obey the invariants.** The safety layer, version location, published test count, format scope, test runner and `docs/` rule live in `PROJECT_MAP.md#invariants`; read them before changing code or docs.
- **Gitignore hygiene before every commit and push.** The pre-commit hook runs `scripts/check_gitignore_hygiene.js`: staged files matching junk patterns block the commit, and untracked junk that is not yet gitignored prints a warning naming the `.gitignore` hole. CI re-checks every tracked file. Never bypass it with `--no-verify`; if it blocks, fix `.gitignore` or remove the files. New junk classes get a pattern in the script (single source of truth), never an ad-hoc ignore.
- **`docs/` is published to the site.** Keep notes, drafts and scratch outside the repository (for example in your temp directory); never put them in `docs/` or in tracked paths.
- Do not commit or push anything unless the user asks for it. Do not rewrite published history, version numbers or release claims as a side effect of another task.
- **Every plan appears in Plannotator.** If the `submit_plan` tool is offered in plan mode, use it; otherwise call the `plannotator` tool with `action: "last"` after presenting the plan. For a plan saved to a file, use `action: "annotate"` with that path. End the turn after opening and wait for the reviewer's feedback.

<!-- lean-ctx -->
## lean-ctx

lean-ctx is active — the MCP tools replace native equivalents.
Full rules: LEAN-CTX.md (open on demand — do not auto-load).
<!-- /lean-ctx -->
