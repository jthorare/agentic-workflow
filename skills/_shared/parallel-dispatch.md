# Parallel Dispatch (shared)

Canonical fan-out rules for skills that spawn multiple subagents. Referenced by autoplan, review, bootstrap, design-shotgun. What an orchestrator keeps in its own context is in `thin-orchestrator.md`.
Referenced via: SHARED_DIR pattern (CD2).

## Rules

1. **Launch all N together, then wait once.** Independent agents are dispatched as one batch so they run concurrently — never sequentially when there is no data dependency. Per host (see `capabilities.md`):
   - **Claude Code:** one message containing N `Agent` tool calls.
   - **Codex:** N `spawn_agent` calls, then a single `wait_agent` over all returned ids.
   - **Cursor:** one message containing N `Task` tool calls.
   - **Antigravity:** N `invoke_subagent` calls in one turn.
2. **Explicit output paths.** Every dispatched agent receives an explicit `--output <absolute path>` (or equivalent instruction naming the exact file it must write). No agent invents its own output location.
3. **Existence-check before consolidation.** The parent verifies each expected output exists and is non-empty before consolidating:

```bash
for f in "${EXPECTED_OUTPUTS[@]}"; do
  [ -s "$f" ] || echo "MISSING OUTPUT: $f"
done
```

4. **Missing output = named failure.** A missing or empty output is reported by name in the consolidated result — never silently skipped and never substituted with invented content.
5. **A background agent reports once.** On Claude Code, a background agent that ends a turn sends the lead an idle notice. The notice carries the text of that turn's last message. So the brief tells the agent:
   - Put the report in the last message of the final turn. Don't also send it with **Message a running agent**: the lead then gets it twice (#3543).
   - End a turn that waits on a monitor or a run with one short line. Each idle turn adds a notice to the lead's context.
6. **Each entry names its tier.** A batch entry may carry `tier: fast | default | strong` (`capabilities.md` "Model tiers"). Entries in one batch may differ: four `fast` lenses and one `strong` verifier is normal. No tier means `default`. A host that can't honor a tier still launches the entry on the default model.
7. **Pass big inputs by path.** The parent writes a big input once under `$AW_DIR/`: a PR diff, a CI failure log, a test log or a rule bundle over 200 lines. Source `$SHARED_DIR/repo-slug.sh` first. Every brief names the file's absolute path. Never paste that text into the parent's context or into each child's prompt: N children would carry N copies. The child reads the file itself.

```bash
source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
mkdir -p "$AW_DIR/dispatch"   # a folder no skill owns: reviews/{n}.patch is review's filtered diff (review-file.md)
gh pr diff "$PR" > "$AW_DIR/dispatch/$PR.patch"   # the briefs name this path; the parent never reads it whole
```
