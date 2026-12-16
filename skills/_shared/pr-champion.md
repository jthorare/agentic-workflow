# PR champion loop (shared)

This loop is now the `/prChampion` skill: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/prChampion/SKILL.md`.
Read that file and follow it. This page stays so that older references still land somewhere.

What changed when it moved:

1. It runs in a subagent. `shipRelease`, `bugFixOrchestrator` and `specToProvenPR` spawn it after they open a PR, and read only its report.
2. It reports `merge-ready at <sha>` only when four gates hold on the PR's head commit. The gates: every check done and
   green, each review bot's review on that commit, zero open threads, and no conflict.
3. It reads failed CI logs from GitHub Actions and Buildkite into files under `$AW_DIR/pr-champion/`, and a fixer subagent
   reads them there.
4. It fixes review threads through **Invoke skill `addressReview`**, not with its own GraphQL calls.

A caller passes `--no-champion` to skip it. The loop never merges.
