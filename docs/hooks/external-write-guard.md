# A repo's exception to the external-write guard

The rule that points here: `.agents/rules/hooks-protocol.md`.

`external-write-guard.sh` refuses `gh pr merge`, `gh pr comment` and `gh pr review` once a session continued without its user.
A repo can keep some of the three open for itself, with a file it checks in (schema: `schemas/repo-config/hooks.schema.json`):

```json
{
  "$schema": "../schemas/repo-config/hooks.schema.json",
  "version": 1,
  "externalWriteGuard": { "repo": "owner/name", "allowUnattended": ["gh pr merge", "gh pr comment", "gh pr review"] }
}
```

The hook stays on. Linear and Slack writes, pushes to main and the destructive-command hooks don't read this file.

- **Which version counts:** the one on the repo's default branch, as the checkout last fetched it (`refs/remotes/<remote>/HEAD`,
  else `main`, else `master`). An edit in the working copy or on an unmerged branch changes nothing.
  When several remotes point at the repo, each one that was ever fetched must allow the command.
- **Which repo:** the gh command must target `repo`, and a remote of the session's checkout must point at it on github.com. The
  copy of the file in a fork opens nothing there, because `repo` names the original.
- **How to write the command:** `gh pr merge 123 --squash -R owner/name`, or with the link of the pull request. A command that
  names no repo is always refused: the hook doesn't guess it from the folder or the remotes.
- **What it refuses:** a variable, `$(...)`, a backtick or a glob in the gh command, a flag it doesn't know, and a gh command in a
  loop, an `if`, `timeout`, `bash -c`, `eval` or `xargs`. Some things refuse anywhere in the call, because they can hide a second
  command: a heredoc, a backtick, `${...}`, `$(...)` in double quotes, a `#` comment after a command, and a redirect to anything
  but a plain file name. Write a long comment to a
  file in an earlier call and pass `--body-file`. With several gh commands in one call, each must pass, all for one repo.
- **Never open:** `--admin`, `--auto` and `--disable-auto`.
- **A bad file** (missing, broken JSON, another version, no `repo`) keeps the block. So does a payload without the session's
  folder. An unknown entry is ignored.

The refusal names the cause and the right form.

The guard stops mistakes. It doesn't stop an agent that wants to get around it: that agent can use `gh api`, a script file, or
write the session's mark (`auto_continued_at` under `$AW_STATE_DIR/judge/sessions/`) or the local git refs. The file also
works in every repo you clone, so a session there may merge and comment in that repo when its base branch says so.

**Cost:** the check runs only for a gh command that is about to be refused. It adds about 15 ms there, and nothing measurable to
other calls.

**Install:** the installed hook is a copy. On each computer the owner runs `bash scripts/install-external-write-guard.sh --provider all`
from a checkout on current `main`. That covers each of Claude Code, Codex, Cursor and Antigravity whose CLI is on PATH. Codex runs a
new or changed hook only after you trust it with `/hooks`.

**Fetch:** the hook never fetches. After every change to the file, fetch the remote that has the repo's address, in each repo the
sessions use. A plain `git fetch` may fetch another remote, and then an entry that was taken out still counts. Worktrees of one
repo share the fetch. In this repo the remote is the one for `jthorare/agentic-workflow`. A clone from before the move has only
the old address, which doesn't count. There, run this once:

```bash
git remote add jthorare https://github.com/jthorare/agentic-workflow.git
git fetch jthorare
```

An address with an SSH host alias (`git@github-work:owner/name`) doesn't count either. Add the https one beside it.

The adapters pass the folder and the command on, so the same file counts for all four. That is tested with payloads in each tool's
format, not in a live Codex, Cursor or Antigravity session.
