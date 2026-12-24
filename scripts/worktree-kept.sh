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
#  2. Writes a holder file <git-dir>/aw-kept/<pid> for this run, then reads the tree's lock from <git-dir>/locked.
#     A tree with no lock: runs `aw-meta worktree-keep <tree> --reason <text>` and notes the lock in aw-kept/by-wrapper.
#     A tree a wrapper locked: adds no lock and shares the keep. Several jobs in one tree share the keep; the last one
#     to end releases it (`aw-meta worktree-keep <tree> --release`), also on TERM, INT and HUP.
#     A tree locked before any wrapper started (a `git worktree lock` or a bare `aw-meta worktree-keep` set by hand):
#     leaves the lock alone, prints one line with its reason on stderr, runs the command and releases nothing.
#     The holder file holds the command's pid. A holder counts while its wrapper or its command is alive, so the job
#     of a wrapper killed with -9 still holds the keep while it runs. A holder with both gone is dropped when the
#     holders are counted: the next wrapper to end after that releases the tree. A wrapper stopped while aw-meta makes
#     the keep leaves aw-kept/keeping; the keep that lands is then a wrapper's, and this or the next wrapper releases
#     it. Start, end and count run under a lock (flock on aw-kept/lock, or a queue of aw-kept/q.<pid> files where there is
#     no flock), so two wrappers that start or end in the same instant make one keep and one release.
#     When aw-kept can't be written there is no holder file. The run that made the keep then remembers it and releases it at
#     its end, unless a holder file of a live run is there.
#  3. A keep that fails (aw-meta refuses the main checkout, a gate tree or a path that is no worktree; aw-meta is not on
#     PATH) prints aw-meta's message and exits 3. The command does not run: a job in an unkept tree is the bug.
#     AW_WORKTREE_KEPT_SOFT=1 turns that into a warning and runs the command without a keep.
#  4. TERM and HUP go on to the command as sent. INT goes on as INT and then TERM, since a command started in the
#     background of a script ignores INT. The wrapper waits for the command, releases, and exits with its code.
#  5. Start the wrapper with `cmd &` or `setsid nohup ... &` and bash sets INT and HUP to ignored before the script runs.
#     A script can't trap a signal that was ignored at entry, so only TERM reaches the wrapper then. Stop such a run with TERM.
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

# The state of the keep: <git-dir>/aw-kept/ holds one file per running wrapper (its pid), by-wrapper (the lock line a
# wrapper's keep made) and the lock for these steps. No state folder for a path git does not know.
kd=""; gd=""
if gd="$(git -C "$tree" rev-parse --absolute-git-dir 2> /dev/null)" && [ -n "$gd" ]; then kd="$gd/aw-kept"; fi
# No command substitution from here on. bash 5.2 runs a trap inside its parser when the signal lands as it reads a
# substitution to expand it. The parser then still looks for the closing parenthesis, the trap's text ends in "unexpected EOF
# while looking for matching `)'", and the signal is lost: the run goes on as if no TERM came. The helpers below set REPLY.
#
# read_line <file>: REPLY is the file's first line, empty when there is none. Fails when there is no file.
read_line() {
  REPLY=""
  [ -f "$1" ] || return 1
  { read -r REPLY < "$1"; } 2> /dev/null
  return 0
}
# lock_line: REPLY is "locked <reason>" or "locked", as `git worktree list --porcelain` prints it, and empty with no lock.
# git keeps a worktree's lock in <git-dir>/locked, with the reason as its text (gitrepository-layout).
lock_line() {
  REPLY=""
  [ -n "$gd" ] && read_line "$gd/locked" || return 0
  REPLY="locked${REPLY:+ $REPLY}"
}
in_steps=0
# ahead [<number>]: whether a live run is before this one in the queue: it has not written its number yet, or its number is
# lower, or the same with a lower pid. With no <number>: whether any other live run is in the queue. Drops a dead run's file.
ahead() {
  local f pid
  for f in "$kd"/q.*; do
    pid="${f##*.}"
    [ "$pid" != "$$" ] && read_line "$f" || continue
    kill -0 "$pid" 2> /dev/null || { rm -f "$f" 2> /dev/null; continue; }
    [ -n "$REPLY" ] && [ -n "${1:-}" ] || return 0
    if [ "$REPLY" -lt "$1" ] || { [ "$REPLY" -eq "$1" ] && [ "$pid" -lt "$$" ]; }; then return 0; fi
  done
  return 1
}
steps_begin() {
  [ -n "$kd" ] && [ "$in_steps" -eq 0 ] || return 0
  if command -v flock > /dev/null 2>&1; then
    # The last release removes aw-kept/lock and aw-kept/ while it holds the lock. A waiter that locked the removed file
    # holds a lock on nothing, so after flock it checks that the path is still the file it locked, and starts over when not.
    # Only that swapped-file case loops without end. A folder or file that can't be made or opened (a read-only git dir)
    # gets 5 tries, since a release may have removed the folder a moment ago, then the run goes on unlocked.
    local fails=0
    while :; do
      if mkdir -p "$kd" 2> /dev/null && { exec 9> "$kd/lock"; } 2> /dev/null; then
        flock 9 || { exec 9>&-; return 0; }
        [ "$kd/lock" -ef /dev/fd/9 ] && break
        exec 9>&-
      else
        fails=$((fails + 1))
        [ "$fails" -lt 5 ] || { exec 9>&-; return 0; }
      fi
      sleep 0.05
    done
    in_steps=1
    return 0
  fi
  # No flock (macOS): a queue, Lamport's bakery lock. Each run writes one file, q.<pid>, and no live run's file but its own:
  #  1. It makes q.<pid> empty: "I am choosing a number".
  #  2. It reads every number there and writes the highest one plus 1 to its file.
  #  3. It waits until no live run is ahead of it, then it holds the lock. It removes its file to let go.
  # Why two runs never hold it at once: a run that comes while another one holds the lock reads that one's number and takes
  # a higher one. Two runs that choose at the same time can take the same number, but each waits for the other's empty file
  # to get its number, and then the lower pid goes first.
  # A dead run's file counts for nothing, so there is no leftover to take over, at whatever moment the run died.
  # A run that can't make its file (a read-only git dir) waits for the live runs in the queue. After 5 tries with nobody
  # there it goes on unlocked.
  local f n=0 fails=0
  until { mkdir -p "$kd" && : > "$kd/q.$$"; } 2> /dev/null; do
    if ! ahead; then
      fails=$((fails + 1))
      [ "$fails" -lt 5 ] || return 0
    fi
    sleep 0.1
  done
  for f in "$kd"/q.*; do
    if read_line "$f" && [ -n "$REPLY" ] && [ "$REPLY" -gt "$n" ]; then n=$REPLY; fi
  done
  n=$((n + 1))
  # A full disk: the empty file can be made, the number can't be written. The run removes its file, so nobody waits for its
  # number, waits until no live run is in the queue, and then goes on unlocked.
  { echo "$n" > "$kd/q.$$"; } 2> /dev/null || { rm -f "$kd/q.$$"; while ahead; do sleep 0.1; done; return 0; }
  while ahead "$n"; do sleep 0.1; done
  in_steps=1
}
# steps_end also ends a wait that a signal stopped: it removes this run's place in the queue in every state.
steps_end() {
  [ -n "$kd" ] || return 0
  if command -v flock > /dev/null 2>&1; then
    [ "$in_steps" -eq 1 ] || return 0
    in_steps=0
    flock -u 9 2> /dev/null; exec 9>&-
    return 0
  fi
  in_steps=0
  [ ! -e "$kd/q.$$" ] || rm -f "$kd/q.$$"
  return 0
}

holder=0
# unnoted: this run made the keep and could write no holder file. made: the lock line of that keep, empty while aw-meta runs.
unnoted=0; made=""
# adopt: aw-kept/keeping is there while a wrapper's keep runs. Found at another time, that wrapper was stopped before it
# noted the keep: a lock that is there with no by-wrapper file is that keep, so note it as a wrapper's.
adopt() {
  [ -n "$kd" ] && [ -f "$kd/keeping" ] || return 0
  lock_line
  if [ -n "$REPLY" ] && [ ! -f "$kd/by-wrapper" ]; then printf '%s\n' "$REPLY" > "$kd/by-wrapper"; fi
  rm -f "$kd/keeping"
}
# count_live: live is the number of holders that still run; the files of the others are dropped.
live=0
count_live() {
  local f pid
  live=0
  for f in "$kd"/[0-9]*; do
    [ -e "$f" ] || continue
    pid="${f##*/}"
    case "$pid" in *[!0-9]*) continue ;; esac
    read_line "$f"
    case "$REPLY" in *[!0-9]*) REPLY="" ;; esac
    # Live while the wrapper or its command runs: a wrapper killed with -9 leaves its command running.
    if kill -0 "$pid" 2> /dev/null || { [ -n "$REPLY" ] && kill -0 "$REPLY" 2> /dev/null; }; then live=$((live + 1)); else rm -f "$f"; fi
  done
}
free_tree() {
  aw-meta worktree-keep "$tree" --release >&2 < /dev/null || echo "$me: warning: the release failed; run: aw-meta worktree-keep $tree --release" >&2
}
# release: this run leaves. The last live holder releases a lock a wrapper made; a lock set by hand stays.
release() {
  local now
  if [ "$holder" -eq 0 ]; then
    if [ "$unnoted" -eq 1 ]; then
      unnoted=0
      count_live; lock_line
      if [ "$live" -eq 0 ] && [ -n "$REPLY" ] && { [ -z "$made" ] || [ "$REPLY" = "$made" ]; }; then free_tree; fi
    fi
    steps_end
    return 0
  fi
  holder=0
  steps_begin
  adopt
  rm -f "$kd/$$"
  count_live
  if [ "$live" -eq 0 ] && [ -f "$kd/by-wrapper" ]; then
    lock_line; now=$REPLY
    read_line "$kd/by-wrapper"
    if [ -n "$now" ] && [ "$now" = "$REPLY" ]; then free_tree; fi
    rm -f "$kd/by-wrapper"
  fi
  # The last one out removes the lock file and the state folder, so a tree that is done holds no leftover. rmdir leaves
  # a folder that still holds a file, and a waiter on the removed lock file starts over (see steps_begin).
  if [ "$live" -eq 0 ] && command -v flock > /dev/null 2>&1; then rm -f "$kd/lock"; fi
  steps_end
  if [ "$live" -eq 0 ]; then rmdir "$kd" 2> /dev/null; fi
  return 0
}
got_signal=0
pass_on() {
  got_signal=1
  # $! and not a variable of ours: it is set as soon as the command is started, so a signal before the next line still
  # reaches the command. With set -u, bash 3.2 stops on a $! that is not set yet, in ${!-} too.
  local job
  set +u; job=$!; set -u
  # No command yet: stop here; the EXIT trap leaves the keep in order.
  [ -n "$job" ] || exit "$2"
  kill -s "$1" "$job" 2> /dev/null
  if [ "$1" = INT ]; then kill -s TERM "$job" 2> /dev/null; fi
  return 0
}
trap release EXIT
trap 'pass_on TERM 143' TERM
trap 'pass_on INT 130' INT
trap 'pass_on HUP 129' HUP

steps_begin
adopt
if [ -n "$kd" ] && [ -d "$kd" ]; then holder=1; : > "$kd/$$" || holder=0; fi
lock_line; line=$REPLY
# A by-wrapper file that does not match the lock is a leftover of an older keep: the lock now is someone else's.
if [ -n "$kd" ] && read_line "$kd/by-wrapper" && [ "$line" != "$REPLY" ]; then rm -f "$kd/by-wrapper"; fi
if [ -n "$line" ]; then
  held="${line#locked}"; held="${held# }"
  if [ -n "$kd" ] && [ -f "$kd/by-wrapper" ]; then
    echo "$me: $tree is already kept (${held:-no reason}); this run shares the keep, the last job to end releases it" >&2
  else
    echo "$me: $tree is already kept (${held:-no reason}); this run releases nothing" >&2
  fi
else
  if command -v aw-meta > /dev/null 2>&1; then
    if [ "$holder" -eq 1 ]; then : > "$kd/keeping"; else unnoted=1; fi
    aw-meta worktree-keep "$tree" --reason "$reason" >&2 < /dev/null 9>&-; keep_rc=$?
    why="the keep failed (aw-meta exit $keep_rc)"
  else
    keep_rc=127
    why="aw-meta is not on PATH"
  fi
  if [ "$keep_rc" -eq 0 ]; then
    lock_line
    if [ "$holder" -eq 1 ]; then printf '%s\n' "$REPLY" > "$kd/by-wrapper"; rm -f "$kd/keeping"; else made=$REPLY; fi
  else
    unnoted=0
    [ "$holder" -eq 1 ] && rm -f "$kd/$$" "$kd/keeping"
    holder=0
    if [ "${AW_WORKTREE_KEPT_SOFT:-0}" = 1 ]; then
      echo "$me: warning: $why; running the command in an unkept tree" >&2
    else
      echo "$me: $why; the command was not run" >&2
      exit 3
    fi
  fi
fi
steps_end

# In the background, so a signal reaches the traps while the command runs. `<&0` keeps the caller's stdin: bash gives a
# background command /dev/null otherwise.
"$@" <&0 9>&- &
child=$!
[ "$holder" -eq 1 ] && echo "$child" > "$kd/$$"
wait "$child"; rc=$?
# A trapped signal ends `wait` early: wait again until the command is gone, then read its real exit code.
while kill -0 "$child" 2> /dev/null; do wait "$child"; rc=$?; done
if [ "$got_signal" -eq 1 ]; then
  wait "$child" 2> /dev/null; last=$?
  [ "$last" -eq 127 ] || rc=$last
fi
exit "$rc"
