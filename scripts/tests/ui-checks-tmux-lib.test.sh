#!/usr/bin/env bash
# Tests for tests/ui-checks/tmux-lib.sh, the private tmux server of a click proof (#7062). The "server of somebody else" here has an invented
# name and a socket in this test's own folder: nothing in this suite names, asks or ends a server it did not start.
set -u
unset TMUX TMUX_PANE
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
LIB="$DIR/tests/ui-checks/tmux-lib.sh"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
command -v tmux > /dev/null || { echo "ok - skipped: tmux not installed"; exit 0; }
W="$(mktemp -d /tmp/ptmux-test-XXXXXX)" && W="$(cd "$W" && pwd -P)" && [ -n "$W" ] || exit 1   # short on macOS too: sockets are made in it
other() { tmux -S "$W/other.sock" -f /dev/null "$@"; }
trap 'other kill-server 2> /dev/null; rm -rf "$W"' EXIT   # tmux-isolation: ok (other gives -S "$W/other.sock")
other new-session -d -s somebody-elses 'sleep 120'

# Run as a proof inside somebody else's tmux: TMUX names their server, TMUX_TMPDIR a folder that does not exist.
out="$(TMUX="$W/other.sock,1,0" TMUX_TMPDIR="$W/missing" bash -c '
  source "$1" || exit 9
  private_tmux_start "$2" || exit 8
  private_tmux new-session -d -s mine "sleep 60"
  echo "mine=$(private_tmux list-sessions -F "#S")"
  echo "path=$([ "$(private_tmux display-message -p "#{socket_path}")" = "$PRIVATE_TMUX_SOCKET" ] && echo full)"
  echo "inside=$(case "$PRIVATE_TMUX_SOCKET" in "$2"/*) echo yes ;; esac)"
  echo "tmux=${TMUX:-unset}"
  # what a scratch Sindri does: a server by name, in the folder that TMUX_TMPDIR names
  tmux -L invented-name -f /dev/null new-session -d -s named "sleep 60"
  named="$(tmux -L invented-name display-message -p "#{socket_path}")"
  echo "named=$(case "$named" in "$PRIVATE_TMUX_DIR"/*) echo inside ;; *) echo "$named" ;; esac)"
  pids="$(private_tmux display-message -p "#{pid}") $(tmux -L invented-name display-message -p "#{pid}")"
  dir="$PRIVATE_TMUX_DIR"
  private_tmux_stop > "$2/stop.log"; echo "stop=$?"
  echo "listed=$(grep -cE "(mine|named):" "$2/stop.log")"
  for i in $(seq 1 100); do left=0; for p in $pids; do kill -0 "$p" 2> /dev/null && left=1; done; [ "$left" = 1 ] || break; sleep 0.1; done
  echo "left=$left dir=$([ -e "$dir" ] && echo present || echo gone)"
  private_tmux list-sessions > /dev/null 2>&1; echo "after=$?"
  private_tmux_stop; echo "again=$?"
' _ "$LIB" "$W" 2> "$W/err")"
check "a proof gets a server of its own, by its full path, and stop ends only what is in its folder" "$(tr '\n' ' ' <<< "$out")" \
  "mine=mine path=full inside=yes tmux=unset named=inside stop=0 listed=2 left=0 dir=gone after=2 again=0 "
check "somebody else's server still runs" "$(other list-sessions -F '#S' 2>&1)" "somebody-elses"

out="$(bash -c 'source "$1"; private_tmux kill-server; echo "rc=$?"' _ "$LIB" 2>&1)"   # tmux-isolation: ok (the refusal is what the case tests)
check "without a start no tmux runs" "$(grep -c 'private_tmux_start first' <<< "$out"):$(grep -c '^rc=2$' <<< "$out")" "1:1"
out="$(bash -c 'source "$1"; private_tmux_start "$2/missing"; echo "rc=$?"' _ "$LIB" "$W" 2>&1)"
check "a folder that is missing is refused" "$(grep -c '^rc=2$' <<< "$out")" "1"
long="$W/$(printf 'x%.0s' $(seq 1 90))"; mkdir -p "$long"
out="$(bash -c 'source "$1"; private_tmux_start "$2"; echo "rc=$?"' _ "$LIB" "$long" 2>&1)"
check "a path too long for a socket is refused, and leaves no folder" "$(grep -c '^rc=2$' <<< "$out"):$(ls -A "$long" | wc -l | tr -d ' ')" "1:0"
# macOS's own TMPDIR is that long: without a folder of the caller's, the proof goes to /tmp.
out="$(TMPDIR="$long" bash -c 'source "$1"; private_tmux_start || exit 8; private_tmux new-session -d -s mine "sleep 60"
  echo "sessions=$(private_tmux list-sessions -F "#S")"; case "$PRIVATE_TMUX_DIR" in "$(cd /tmp && pwd -P)"/ptmux-*) echo short ;; *) echo "$PRIVATE_TMUX_DIR" ;; esac
  dir="$PRIVATE_TMUX_DIR"; private_tmux_stop > /dev/null; [ -e "$dir" ] && echo present || echo gone' _ "$LIB" 2>&1)"
check "a TMPDIR too long for a socket: the proof's folder is in /tmp, and nothing stays" "$(tr '\n' ' ' <<< "$out"):$(ls -A "$long" | wc -l | tr -d ' ')" "sessions=mine short gone :0"
out="$(bash -c 'source "$1"; private_tmux_start "$2" || exit 8; mv "$PRIVATE_TMUX_DIR" "$2/moved"; ln -s "$2" "$PRIVATE_TMUX_DIR"; private_tmux_stop; echo "rc=$?"' _ "$LIB" "$W" 2>&1)"
check "stop refuses a folder that is no longer its own" "$(grep -c '^rc=2$' <<< "$out"):$(other list-sessions -F '#S' 2>&1)" "1:somebody-elses"
if [ -r /proc/self/stat ]; then
  check "e2e-lib.sh offers it" "$(bash -c 'source "$1/tests/ui-checks/e2e-lib.sh"; type -t private_tmux_start private_tmux private_tmux_stop' _ "$DIR" | tr '\n' ' ')" "function function function "
fi
exit "$fail"
