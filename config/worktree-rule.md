## Worktrees: one rule

This rule wins over any other worktree text in this file, the clove block too.

- In a Sindri-profiled repo (its root is in the Sindri profile's `repos`; `sindri repo status` exits 0 there), make a worktree with `sindri worktree create <branch> --json`, or the MCP tool `worktree_create`. Never run `git worktree add` or `clove new` there. Never use Claude's `EnterWorktree` or `isolation: "worktree"` there. One exception: a `git worktree add` that names its start commit (a baseline or PR-head tree) stays allowed. That lasts until `sindri worktree create` takes `--base` (#5154).
- In a clove repo that isn't profiled (`clove repos` lists it), run `clove new <branch> --json`.
- With `AW_SINDRI_DISABLE=1` set, Sindri is off: the clove rule applies in every repo.
