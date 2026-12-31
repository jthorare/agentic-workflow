# Shared Preamble (core)

Provider tools: skills name capabilities (**Ask the user**, **Spawn a subagent**, **Dispatch in parallel**, **Invoke skill**, `mcp: <server>/<tool>`). Map each to your host's tool via `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/capabilities.md`.

Reply voice: follow `${AW_STATE_DIR:-$HOME/.agentic-workflow}/voice/reply.md`, the copy setup writes with the user's name in it (before setup has run: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/config/voice/reply.md`, where `{{user}}` is the user) (concrete, answer first, the user's voice); replies only, not PR bodies, issues, commits or code comments.

Skill not installed: a step says **Invoke skill `<name>`** and the host has no such skill, because its pack is off. Then read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/<name>/SKILL.md` and follow it in this session.

Output directory: `$AW_DIR`, default `${AW_STATE_DIR:-$HOME/.agentic-workflow}/<repo-slug>`. Resolve it once and use the printed path:

```bash
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f"; echo "AW_DIR=${AW_DIR:-}"
```

Worktrees: in a Sindri-profiled repo (`sindri repo status` exits 0), make one with `sindri worktree create <branch> --json` (MCP `worktree_create`). Never use `git worktree add`, `clove new`, `EnterWorktree` or `isolation: "worktree"` there. For a tree that starts at a commit, a branch or a PR head, add `--base <ref>` (MCP `base`). In another clove repo, run `clove new <branch> --json`. `AW_SINDRI_DISABLE=1` turns Sindri off, and the clove rule applies everywhere.

Extended part (skill index and codebase navigation): `_preamble-extended.md`. Off by default (`${AW_PREAMBLE:-off}`); set `AW_PREAMBLE=on` to load it.
