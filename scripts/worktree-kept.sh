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
#  2. Writes a holder file <git-dir>/aw-kept/<pid> for this run, then reads `git worktree list --porcelain`.
#     A tree with no lock: runs `aw-meta worktree-keep <tree> --reason <text>` and notes the lock in aw-kept/by-wrapper.
#     A tree a wrapper locked: adds no lock and shares the keep. Several jobs in one tree share the keep; the last one
#     to end releases it (`aw-meta worktree-keep <tree> --release`), also on TERM, INT and HUP.
#     A tree locked before any wrapper started (a `git worktree lock` or a bare `aw-meta worktree-keep` set by hand):
#     leaves the lock alone, prints one line with its reason on stderr, runs the command and releases nothing.
#     The holder file holds the command's pid. A holder counts while its wrapper or its command is alive, so the job
#     of a wrapper killed with -9 still holds the keep while it runs. A holder with both gone is dropped when the
#     holders are counted: the next wrapper to end after that releases the tree. A wrapper stopped while aw-meta makes
#     the keep leaves aw-kept/keeping; the keep that lands is then a wrapper's, and this or the next wrapper releases
#     it. Start, end and count run under a lock on aw-kept/lock (flock, or a lock folder where there is no flock), so
#     two wrappers that start or end in the same instant make one keep and one release.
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
kd=""
if gd="$(git -C "$tree" rev-parse --absolute-git-dir 2> /dev/null)" && [ -n "$gd" ]; then kd="$gd/aw-kept"; fi
lock_line() {
  git -C "$tree" worktree list --porcelain 2> /dev/null | awk -v t="$tree" '
    /^worktree / { cur = substr($0, 10) }
    /^locked/ && cur == t { print; exit }'
}
in_steps=0
# can_write: whether a folder can be made in aw-kept now. The name is this run's own, so a folder of another run is never the
# reason it fails.
can_write() {
  rmdir "$kd/try.$$" 2> /dev/null
  mkdir -p "$kd" 2> /dev/null && mkdir "$kd/try.$$" 2> /dev/null && rmdir "$kd/try.$$" 2> /dev/null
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
  # No flock (macOS): the lock is the folder lock.d, made by mkdir, with its owner's pid in lock.d/pid.
  # A leftover is a folder whose owner is dead, or that has had no pid file for 3 s (its owner died before it wrote one).
  # Only the holder of the claim folder lock.claim.<owner> may remove a leftover, and it reads the owner again first.
  # Why two waiters can't both take one leftover: mkdir gives the claim for owner D to one of them. A lock.d of D is
  # removed only under that claim, so while the claim holder still reads D, the folder is D's old one and nobody else
  # removes it. A waiter that read D earlier and gets the claim later reads a new owner (or none) and removes nothing.
  # The same holds for a claim: a live claimer writes its pid within a few file calls, so a claim that a waiter has read
  # with no pid for 3 s in a row is a dead waiter's, and a fresh claim is never that old.
  # (One gap: a live claimer stalled for over 3 s between its mkdir and its pid write, by SIGSTOP or heavy swap, can lose its
  # claim and then remove a newer owner's lock.d. It takes two such stalls in a row.)
  # After the removal every waiter is back at the plain mkdir, which one of them wins.
  # A live owner is waited for as long as it runs. With no live owner, the wait needs a folder it can write, to make lock.d
  # or to remove a leftover: 5 tries in a row that can't write (a read-only git dir), then the run goes on unlocked.
  local owner claim empty=0 cempty=0 fails=0
  until mkdir -p "$kd" 2> /dev/null && mkdir "$kd/lock.d" 2> /dev/null; do
    owner="$(cat "$kd/lock.d/pid" 2> /dev/null)"
    if { [ -n "$owner" ] && kill -0 "$owner" 2> /dev/null; } || can_write; then
      fails=0
    else
      fails=$((fails + 1))
      [ "$fails" -lt 5 ] || return 0
      sleep 0.1
      continue
    fi
    if [ -z "$owner" ]; then empty=$((empty + 1)); else empty=0; fi
    if { [ -n "$owner" ] && ! kill -0 "$owner" 2> /dev/null; } || [ "$empty" -gt 30 ]; then
      claim="$kd/lock.claim.${owner:-none}"
      if mkdir "$claim" 2> /dev/null; then
        echo $$ > "$claim/pid"
        if [ "$(cat "$kd/lock.d/pid" 2> /dev/null)" = "$owner" ]; then rm -f "$kd/lock.d/pid"; rmdir "$kd/lock.d" 2> /dev/null; fi
        rm -f "$claim/pid"; rmdir "$claim" 2> /dev/null
        empty=0; cempty=0
        continue
      fi
      # A claim whose holder died stays: remove it when its pid is dead. The claim is held for a few file calls only.
      owner="$(cat "$claim/pid" 2> /dev/null)"
      # A claim with no pid file for 3 s is a waiter killed between its mkdir and its pid: remove it, as lock.d is.
      if [ -z "$owner" ]; then cempty=$((cempty + 1)); else cempty=0; fi
      if { [ -n "$owner" ] && ! kill -0 "$owner" 2> /dev/null; } || [ "$cempty" -gt 30 ]; then
        rm -f "$claim/pid"; rmdir "$claim" 2> /dev/null; cempty=0
      fi
    fi
    sleep 0.1
  done
  # Only now is the lock this run's: steps_end after a signal in the wait must not remove the owner's lock.d.
  in_steps=1
  echo $$ > "$kd/lock.d/pid"
}
steps_end() {
  [ "$in_steps" -eq 1 ] || return 0
  in_steps=0
  if command -v flock > /dev/null 2>&1; then flock -u 9 2> /dev/null; exec 9>&-; return 0; fi
  rm -f "$kd/lock.d/pid"; rmdir "$kd/lock.d" 2> /dev/null
  return 0
}

child=""
holder=0
# adopt: aw-kept/keeping is there while a wrapper's keep runs. Found at another time, that wrapper was stopped before it
# noted the keep: a lock that is there with no by-wrapper file is that keep, so note it as a wrapper's.
adopt() {
  [ -n "$kd" ] && [ -f "$kd/keeping" ] || return 0
  local now
  now="$(lock_line)"
  if [ -n "$now" ] && [ ! -f "$kd/by-wrapper" ]; then printf '%s\n' "$now" > "$kd/by-wrapper"; fi
  rm -f "$kd/keeping"
}
# release: this run leaves. The last live holder releases a lock a wrapper made; a lock set by hand stays.
release() {
  [ "$holder" -eq 1 ] || { steps_end; return 0; }
  holder=0
  steps_begin
  adopt
  rm -f "$kd/$$"
  local f pid job live=0 now
  for f in "$kd"/[0-9]*; do
    [ -e "$f" ] || continue
    pid="${f##*/}"
    case "$pid" in *[!0-9]*) continue ;; esac
    job="$(cat "$f" 2> /dev/null)"
    case "$job" in *[!0-9]*) job="" ;; esac
    # Live while the wrapper or its command runs: a wrapper killed with -9 leaves its command running.
    if kill -0 "$pid" 2> /dev/null || { [ -n "$job" ] && kill -0 "$job" 2> /dev/null; }; then live=$((live + 1)); else rm -f "$f"; fi
  done
  if [ "$live" -eq 0 ] && [ -f "$kd/by-wrapper" ]; then
    now="$(lock_line)"
    if [ -n "$now" ] && [ "$now" = "$(cat "$kd/by-wrapper")" ]; then
      aw-meta worktree-keep "$tree" --release >&2 < /dev/null || echo "$me: warning: the release failed; run: aw-meta worktree-keep $tree --release" >&2
    fi
    rm -f "$kd/by-wrapper"
  fi
  # The last one out removes the lock file and the state folder, so a tree that is done holds no leftover. rmdir leaves
  # a folder that still holds a file, and a waiter on the removed lock file starts over (see steps_begin).
  if [ "$live" -eq 0 ] && command -v flock > /dev/null 2>&1; then rm -f "$kd/lock"; rmdir "$kd" 2> /dev/null; fi
  steps_end
}
got_signal=0
pass_on() {
  got_signal=1
  # No command yet: stop here; the EXIT trap leaves the keep in order.
  [ -n "$child" ] || exit "$2"
  kill -s "$1" "$child" 2> /dev/null
  if [ "$1" = INT ]; then kill -s TERM "$child" 2> /dev/null; fi
  return 0
}
trap release EXIT
trap 'pass_on TERM 143' TERM
trap 'pass_on INT 130' INT
trap 'pass_on HUP 129' HUP

steps_begin
adopt
if [ -n "$kd" ] && [ -d "$kd" ]; then : > "$kd/$$" && holder=1; fi
line="$(lock_line)"
# A by-wrapper file that does not match the lock is a leftover of an older keep: the lock now is someone else's.
if [ -n "$kd" ] && [ -f "$kd/by-wrapper" ] && [ "$line" != "$(cat "$kd/by-wrapper")" ]; then rm -f "$kd/by-wrapper"; fi
if [ -n "$line" ]; then
  held="${line#locked}"; held="${held# }"
  if [ -n "$kd" ] && [ -f "$kd/by-wrapper" ]; then
    echo "$me: $tree is already kept (${held:-no reason}); this run shares the keep, the last job to end releases it" >&2
  else
    echo "$me: $tree is already kept (${held:-no reason}); this run releases nothing" >&2
  fi
else
  if command -v aw-meta > /dev/null 2>&1; then
    [ "$holder" -eq 1 ] && : > "$kd/keeping"
    aw-meta worktree-keep "$tree" --reason "$reason" >&2 < /dev/null 9>&-; keep_rc=$?
    why="the keep failed (aw-meta exit $keep_rc)"
  else
    keep_rc=127
    why="aw-meta is not on PATH"
  fi
  if [ "$keep_rc" -eq 0 ]; then
    [ "$holder" -eq 1 ] && { lock_line > "$kd/by-wrapper"; rm -f "$kd/keeping"; }
  else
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
