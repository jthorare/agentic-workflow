#!/usr/bin/env bash
# scripts/worktree-kept.sh — run one command with its worktree kept from every aw-meta sweep (issue 4604).
#
#   worktree-kept.sh [--tree <path>] --reason <text> -- <command...>
#
# A queued job (a detached gate script, a before and after screenshots run) has no process in its tree while it waits, so
# `aw-meta merge-run` and `worktree-sweep` see an idle tree and remove it under the job. Start the job through this
# wrapper and the keep no longer depends on the lane's memory:
#   setsid nohup scripts/worktree-kept.sh --reason "gate for #123" -- bash gate.sh > gate.log 2>&1 < /dev/null &
#
# What it does:
#  1. Finds the tree: --tree (a subdirectory names its worktree), else the worktree of the current directory.
#  2. Reads `git worktree list --porcelain`. A tree with no lock: runs `aw-meta worktree-keep <tree> --reason <text>`,
#     then the command, then `aw-meta worktree-keep <tree> --release` when the command ends, also on TERM, INT and HUP.
#     A tree that is already locked (another job's keep, or a `git worktree lock` set by hand): leaves the lock alone,
#     prints one line with its reason on stderr, runs the command and releases nothing. So a second or nested job in
#     one tree never frees the first job's keep. The first job's release still frees the tree for both.
#  3. A keep that fails (aw-meta refuses the main checkout, a gate tree or a path that is no worktree; aw-meta is not on
#     PATH) prints aw-meta's message and exits 3. The command does not run: a job in an unkept tree is the bug.
#     AW_WORKTREE_KEPT_SOFT=1 turns that into a warning and runs the command without a keep.
#  4. TERM and HUP go on to the command as sent. INT goes on as INT and then TERM, since a command started in the
#     background of a script ignores INT. The wrapper waits for the command, releases, and exits with its code.
# aw-meta is found on PATH. Its output goes to stderr, so stdout holds only the command's output. No tmux, no terminal.
# Exit: the command's own code (128 + the signal number when a signal ended it, 127 when it was not found), 2 on a usage
# error or when no tree could be found, 3 when the keep failed and the command was not run.
set -u
usage="usage: worktree-kept.sh [--tree <path>] --reason <text> -- <command...>"
me=worktree-kept
bad() { echo "$me: $1 ($usage)" >&2; exit 2; }
tree=""; reason=""; have_reason=0; have_dashes=0
while [ $# -gt 0 ]; do
  case "$1" in
    --tree) [ $# -ge 2 ] || bad "--tree needs a value"; tree=$2; shift 2 ;;
    --reason) [ $# -ge 2 ] || bad "--reason needs a value"; reason=$2; have_reason=1; shift 2 ;;
    -h|--help) echo "$usage"; exit 0 ;;
    --) shift; have_dashes=1; break ;;
    *) bad "unknown option $1" ;;
  esac
done
[ "$have_dashes" -eq 1 ] || bad "no -- before the command"
[ $# -ge 1 ] || bad "no command"
[ "$have_reason" -eq 1 ] || bad "no --reason"
[ -n "$reason" ] || bad "--reason is empty"

if [ -z "$tree" ]; then
  tree="$(git rev-parse --show-toplevel 2> /dev/null)" || bad "the current directory is in no git worktree; pass --tree"
elif top="$(git -C "$tree" rev-parse --show-toplevel 2> /dev/null)" && [ -n "$top" ]; then
  tree=$top
fi
# A --tree that git does not know stays as given: aw-meta refuses it below, with its own message.

# The lock of this tree, as git prints it: nothing when there is none, "locked" or "locked <reason>" when there is one.
lock_line="$(git -C "$tree" worktree list --porcelain 2> /dev/null | awk -v t="$tree" '
  /^worktree / { cur = substr($0, 10) }
  /^locked/ && cur == t { print; exit }')"

took=0
if [ -n "$lock_line" ]; then
  held="${lock_line#locked}"; held="${held# }"
  echo "$me: $tree is already kept (${held:-no reason}); this run releases nothing" >&2
else
  if command -v aw-meta > /dev/null 2>&1; then
    aw-meta worktree-keep "$tree" --reason "$reason" >&2 < /dev/null; keep_rc=$?
    why="the keep failed (aw-meta exit $keep_rc)"
  else
    keep_rc=127
    why="aw-meta is not on PATH"
  fi
  if [ "$keep_rc" -eq 0 ]; then
    took=1
  elif [ "${AW_WORKTREE_KEPT_SOFT:-0}" = 1 ]; then
    echo "$me: warning: $why; running the command in an unkept tree" >&2
  else
    echo "$me: $why; the command was not run" >&2
    exit 3
  fi
fi

child=""
release() {
  [ "$took" -eq 1 ] || return 0
  took=0
  aw-meta worktree-keep "$tree" --release >&2 < /dev/null || echo "$me: warning: the release failed; run: aw-meta worktree-keep $tree --release" >&2
}
got_signal=0
pass_on() {
  got_signal=1
  [ -n "$child" ] || return 0
  kill -s "$1" "$child" 2> /dev/null
  if [ "$1" = INT ]; then kill -s TERM "$child" 2> /dev/null; fi
  return 0
}
trap release EXIT
trap 'pass_on TERM' TERM
trap 'pass_on INT' INT
trap 'pass_on HUP' HUP

# In the background, so a signal reaches the traps while the command runs. `<&0` keeps the caller's stdin: bash gives a
# background command /dev/null otherwise.
"$@" <&0 &
child=$!
wait "$child"; rc=$?
# A trapped signal ends `wait` early: wait again until the command is gone, then read its real exit code.
while kill -0 "$child" 2> /dev/null; do wait "$child"; rc=$?; done
if [ "$got_signal" -eq 1 ]; then
  wait "$child" 2> /dev/null; last=$?
  [ "$last" -eq 127 ] || rc=$last
fi
exit "$rc"
