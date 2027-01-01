---
name: prune-prose
description: "Use to remove redundant warnings from AGENTS.md or .agents/rules when a live analyzer or test already enforces them. Keep rules that lack proof."
argument-hint: "[files or folder]"
allowed-tools: Read, Glob, Grep, Edit, Write, Bash(git *), Bash(bash *), Bash(jq *), Bash(node *)
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# Prune redundant prose

Run the [Result block](#result-block) gate now. With `AW_RESULT=1`, the final reply opens with the `aw-result` block on every exit.

The extra pack (`./setup.sh --with-extra`) includes this manual audit. Run it after adding checks or during a quarterly review.
No stock workflow schedules it.

## Git mode

Read `${AW_GIT_MODE:-full}`. Both modes allow local file edits. Leave Git state alone, even in `readonly`.
Never stage, commit, push or open a PR.

## Audit

1. Inventory the active checks from the repo root. Read the AW1001+ diagnostics in `src/Aw.Analyzers/*.cs`,
   architecture tests in `tests/Aw.Architecture.Tests/*.cs` and suites in `scripts/tests/*.test.sh`.
   Check registration, severity, exclusions and which files or projects the build or test runner covers.
2. Read `AGENTS.md` and `.agents/rules/*.md`. Audit both by default. Restrict the audit to any supplied paths within that set.
   Treat scope as paths only. Skip symlinks, generated sections and files with pending edits.
   Match each “don't”, “always” or “never” warning to a check with the same scope, conditions and exceptions.
   Keep partial matches, examples and guidance the check cannot enforce.
   Flag security, authentication, authorization and sandbox rules for human review.
3. Prove each candidate. Run a focused test that asserts the exact violation, or try a bad input and a valid control in scratch space.
   Require the expected diagnostic or rejection and a passing control. Use the repo's build lock for tests.
   Keep the rule if the check fails, skips, or accepts the violation. Never weaken a check to make it pass.
   Record the original file and line, exact diagnostic ID or test name, command and outcome for each proven match.
   Before editing, obtain explicit human sign-off for each flagged deletion. Quote its file, line, rule and proof.
   A general cleanup request grants no sign-off. Keep declined rules. Under Sindri, use `waiting` for missing approvals and stop.
4. Delete only proven warnings with the required approvals. Preserve short reasons, AW10xx IDs, front matter and rule files.
   Check for pending changes to the generated index and links first. Stop if a sync would overwrite them.
   Run `bash scripts/sync-rules.sh`, `node scripts/check-rules.mjs` and `bash scripts/check-prose.sh --base HEAD` with the edited paths on the last command.
   Inspect the diff. On failure or unexpected edits, undo only your changes and ask how to resolve the blocker.
   Draft a cleanup PR title and body in the reply. Pair each deletion with its proof and list the checks that passed.
   If nothing qualifies, leave the files alone and explain what you kept.

## Next steps

Suggest `/verify-changed` to check the cleanup before opening a PR.

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null
echo "AW_DIR=${AW_DIR:-}"
echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"
echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
```

With `AW_RESULT=0`, skip the file and block. With `AW_RESULT=1`, first write JSON to
`$AW_DIR/results/prune-prose-<timestamp>.json` using `date +%Y%m%d-%H%M%S`.

When `AW_RESULT_SKILL=prune-prose`, write to the printed `AW_RESULT_FILE` instead.
Put any blocking question in `"waiting"` as one nonempty line in that mode. Never ask interactively.
Omit `waiting` on completion. After the last tool call, open the reply with the same JSON in a fenced block.

Use `PRUNED` after validated deletions. Use `CLEAN` for zero deletions, including while waiting.
List absolute paths of edited files in `artifacts`. Give a one-line summary.

Write `removed_lines` as a decimal string counting deleted warning lines.
Join diagnostic IDs or exact test names (script paths for Bash) with commas in `proof_refs`. Use `"none"` for zero deletions.

```aw-result
{
  "skill": "prune-prose",
  "verdict": "PRUNED",
  "artifacts": ["/repo/AGENTS.md"],
  "summary": "Removed a warning that the analyzer enforces.",
  "removed_lines": "1",
  "proof_refs": "AW1001"
}
```
