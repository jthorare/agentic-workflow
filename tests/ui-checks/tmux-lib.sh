# tests/ui-checks/tmux-lib.sh — the private tmux server of a click proof (#7062). Source it from any trial script that needs a tmux, also
# from one that is not in the repo; e2e-lib.sh sources it for the checks here. A bash suite uses scripts/test-tmux.sh.
#
# Why: `tmux -L <name>` looks the name up in TMUX_TMPDIR, and when that folder is missing it uses /tmp without a word. There the same name
# is the server that holds every agent's terminal, and a `kill-server` ended all of them once. So every call here gives the full socket path.
#
#   private_tmux_start [<folder>]  a new folder of this proof in <folder>, with the socket in it. The default is $TMPDIR, and /tmp when that path is
#                                  too long for a socket, as macOS's own is. TMUX and TMUX_PANE are unset.
#                                  TMUX_TMPDIR is exported as an existing folder in it, so the tmux server of a scratch Sindri that the proof
#                                  starts afterwards lands there too. Sets PRIVATE_TMUX_DIR and PRIVATE_TMUX_SOCKET
#   private_tmux <tmux args>       tmux on that server: private_tmux new-session -d -s a cat
#   private_tmux_stop              prints the sessions of each server whose socket is in the proof's folder, ends those servers and removes the
#                                  folder. Nothing to stop is fine. Call it in the EXIT trap, after `sindri stop`
# Each returns 2, with one line on stderr, when it refuses.
PRIVATE_TMUX_DIR=""
PRIVATE_TMUX_SOCKET=""
PRIVATE_TMUX_MARKER=".private-tmux"

_private_tmux_no() { echo "private-tmux: $*" >&2; return 2; }

# The longest socket a scratch Sindri makes in <folder>/ptmux-XXXXXX fits: macOS allows 103 characters, Linux 107.
_private_tmux_fits() { local longest; longest="$1/ptmux-XXXXXX/named/tmux-$(id -u)/sindri-launch-00000000"; [ "${#longest}" -le 103 ]; }

private_tmux_start() {
  local parent dir
  [ -z "$PRIVATE_TMUX_DIR" ] || { _private_tmux_no "already started in $PRIVATE_TMUX_DIR"; return 2; }
  parent="$(cd "${1:-${TMPDIR:-/tmp}}" 2> /dev/null && pwd -P)" || { _private_tmux_no "no folder ${1:-${TMPDIR:-/tmp}}"; return 2; }
  if ! _private_tmux_fits "$parent"; then
    [ $# -eq 0 ] || { _private_tmux_no "$parent is too long a path for a tmux socket: pass a shorter folder"; return 2; }
    parent="$(cd /tmp && pwd -P)"
  fi
  dir="$(mktemp -d "$parent/ptmux-XXXXXX")" || { _private_tmux_no "could not make a folder in $parent"; return 2; }
  mkdir "$dir/named" && : > "$dir/$PRIVATE_TMUX_MARKER" || { _private_tmux_no "could not fill $dir"; return 2; }
  PRIVATE_TMUX_DIR="$dir"
  PRIVATE_TMUX_SOCKET="$dir/t.sock"
  unset TMUX TMUX_PANE
  export TMUX_TMPDIR="$dir/named"
}

private_tmux() {
  [ -n "$PRIVATE_TMUX_SOCKET" ] || { _private_tmux_no "call private_tmux_start first"; return 2; }
  env -u TMUX -u TMUX_PANE tmux -S "$PRIVATE_TMUX_SOCKET" -f /dev/null "$@"
}

private_tmux_stop() {
  local dir="$PRIVATE_TMUX_DIR" sock
  [ -n "$dir" ] || return 0
  if [ -L "$dir" ] || [ ! -O "$dir" ] || [ ! -f "$dir/$PRIVATE_TMUX_MARKER" ]; then
    _private_tmux_no "$dir is not the folder this proof made: nothing ended, nothing removed"; return 2
  fi
  while IFS= read -r sock; do
    [ -n "$sock" ] || continue
    echo "private-tmux: ending $sock with:"
    env -u TMUX tmux -S "$sock" list-sessions 2> /dev/null
    env -u TMUX tmux -S "$sock" kill-server 2> /dev/null
  done <<< "$(find "$dir" -type s 2> /dev/null)"
  rm -rf -- "$dir"
  PRIVATE_TMUX_DIR="" PRIVATE_TMUX_SOCKET=""
}
