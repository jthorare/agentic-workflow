# Review Reference: Evidence Kinds, Sprawl Gate & Finding Merge

Loaded on demand during Steps 3, 6.5, and 7 of `skills/review/SKILL.md`.

## Required Regression Kinds (Step 3)

Pass `--require-kind <kind>` to `evidence-select.sh check` for each applicable diff surface:

| The diff | Kinds |
|---|---|
| Writes to a store (save, update, multi-step write) | `persisted-save`, `partial-write` |
| Adds or changes a feature flag | `flag-off` |
| Changes an HTTP route, RPC, or client calling it | `compat-new-client-old-server`, `compat-old-client-new-server`, `cancel` |
| Changes a query or loop over the database | `query-count` |
| Adds or changes a guard (check, limit, permission) | `guard-removed` |

A diff with none of these passes no `--require-kind`. A desktop UI diff counts as covered only by a pack with `platform: "desktop"`.

## Sprawl & Duplication Gate (Step 6.5)

Three evidence sources: (1) `{number}-duplicates.json` (`dup-index.sh` / `sindri index duplicates`), (2) Sindri `context_query` + `context_neighbors` (or `sindri context query`) plus `rg` recorded in the lens's `search` field, (3) intra-diff copies.

| Class | Severity | Slug (`gate: "sprawl"`) |
|-------|----------|-------------------------|
| Repo-wide duplicate repeating an exported helper/module | `blocking` | `repeats-existing-helper` |
| Sibling or intra-diff copy-paste (≥2 copies, or copies already diverge on edge cases → `blocking`; 1 matching copy → `issue`) | `blocking` or `issue` | `copies-sibling-code` |
| Needless indirection (1-caller forwarding wrapper; `blocking` when it forks a schema/contract) | `issue` / `blocking` | none (no `gate` field) |

Status rules:
- `dup-index.sh` state `ok`: empty findings is a clean `PASS`.
- State `stale`, `uncovered`, or `unavailable`: lens must run its own search and populate `search`; clean own search → `PASS (own search: <reason_code>)`, missing `search` → `owner-checks.sh` adds blocking `duplicate-scan-<reason_code>` → `BLOCKED`.
- Missing, empty, or invalid duplication lens JSON → `BLOCKED`.
- Any open blocking `gate: "sprawl"`, open `from_index` duplicate (`open: true`), or `duplicate-scan-*` → `BLOCKED`; else `PASS`. Author dispositions `reuse` or `intentional` (with reason) close an index duplicate.

## Finding Merge & Stable IDs (Step 7)

1. Apply verifier `verdicts` (drop `keep: false`, apply adjusted severity) and add verifier `issues`. `owner-checks.sh findings` runs after the verifier so verifier never drops `duplicate-scan-*`, open `from_index` duplicates, `deps-check-failed`, or `deps-check-*`.
2. **Deduplicate** findings on the same `path` about the same problem: keep higher severity, clearer body, first lens's `id`/`lens_id`, and append the other lens's reasoning in one sentence.
   - A gate finding (`gate` field) merges only with a finding of the same `gate`, never a defect finding.
   - A `from_index: true` finding keeps its `dup-<new>-matches-<existing>` ID and existing-symbol pointer.
   - A `[rule-conflict]` suggestion stays its own finding, never merged into another finding.
3. **Stable IDs via `finding-id.sh`** (skip `from_index` findings; `path: null` findings keep kebab-case ID or `gate-slug.sh id <gate> <slug>`):
   - For gate findings, validate the problem slug first: `bash "$S/gate-slug.sh" check <gate> <problem-slug>`.
   - Drop any line number or SHA from the problem part; save original lens slug as `lens_id`.
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
   R="$AW_DIR/reviews"
   saved="$(jq -r --arg p "<path>" '.reviewers[].issues[] | select(.path == $p)
     | if .lens_id then "\(.id)=\(.lens_id)@\(if .line_gone then "-" else .line // "" end)" else .id // empty end' "$R/{number}.json" 2>/dev/null || true)"
   addressed="$(jq -r --arg p "<path>" '.reviewers[].issues[] | select(.path == $p and (.addressed == true or .stale == true)) | .id // empty' "$R/{number}.json" 2>/dev/null || true)"
   other="$(jq -r --arg p "<path>" '.reviewers[].issues[] | select(.path != $p) | .id // empty' "$R/{number}.json" 2>/dev/null || true)"
   from="$(jq -r '.commit_sha // empty' "$R/{number}.json" 2>/dev/null || true)"
   gate_ids="$(bash "$S/gate-slug.sh" ids)"
   bash "$S/finding-id.sh" id "<path>" "<lens_id>" ${line:+--line "$line"} $saved --addressed $addressed --seen <id@line ...> --other $other $gate_ids <id ...> \
     --run <lens id@line ...> ${from:+--from "$from" --to "{head_sha}"}
   ```
   - After all calls for a `path`, when `{number}.json` exists, run `near-pairs.sh`:
     ```bash
     source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
     S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
     R="$AW_DIR/reviews"
     bash "$S/near-pairs.sh" "$R/{number}.json" "{head_sha}" "<path>" <id@line ...>
     ```
     If any returned saved finding describes a **different problem**, run `finding-id.sh` once more for that finding only, taking each saved id of a different problem out of `saved` (keep each `(` for Bash 3.2) and passing all kept and new IDs in `--seen`:
     ```bash
     fixed=" <the saved ids of the different problems> "
     saved="$(for e in $saved; do case "$fixed" in (*" ${e%%=*} "*) echo "${e%@*}@-" ;; (*) echo "$e" ;; esac; done)"
     ```
     Stop if the new answer is already in `--seen` (merge on the same line); otherwise run `near-pairs.sh` on it alone, and if that saved id is a different problem too, add it to `fixed` and repeat (on exit 2, keep IDs and quote stderr).
   - Then restore closed gate IDs on that `path` once per `(gate, slug)`:
     ```bash
     source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
     S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
     R="$AW_DIR/reviews"
     bash "$S/gate-reopen.sh" --ids "$R/{number}.json" "{head_sha}" "<path>" <gate> <slug> <id@line ...>
     ```
4. **Cap & metadata:** sort `blocking > issue > suggestion > nit` (defects before gate findings), keep top **8** plus all blocking sprawl findings on top of the 8; count dropped findings as `cut`. Set `source: "review"`, `addressed: false`, `posted_comment_id: null`, `thread_id: null` on new findings.
