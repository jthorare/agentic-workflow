## Worktrees: one rule

This rule wins over any other worktree text in this file, the clove block too.

- In a Sindri-profiled repo (its root is in the Sindri profile's `repos`; `sindri repo status` exits 0 there), make a worktree with `sindri worktree create <branch> --json`, or the MCP tool `worktree_create`. Never run `git worktree add` or `clove new` there. Never use Claude's `EnterWorktree` or `isolation: "worktree"` there. For a tree that starts at a commit, a branch or a PR head, add `--base <ref>` (MCP `base`): the hook denies every `git worktree add` there, with or without a start point.
- In a clove repo that isn't profiled (`clove repos` lists it), run `clove new <branch> --json`.
- With `AW_SINDRI_DISABLE=1` set, Sindri is off: the clove rule applies in every repo.
