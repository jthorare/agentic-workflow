#!/usr/bin/env bash
# scripts/typing-lag.sh — how long a typed key takes to come back as a picture of the terminal (issue 5742).
#
#   typing-lag.sh [--panes N] [--keys N] [--rate N] [--count-tmux]
#
# It starts a scratch Sindri (a temp home, its own tmux server), opens N terminal WebSockets (1 by default), types
# into the first and prints p50 and p95, the lost and the swapped keys. The other panes write a line 5 times a second
# and are open as panes on screen without focus.
# Two parts are timed: key to the pane's program (socket, server, tmux), and the program to the frame (tmux, capture,
# socket). The app's drawing of the frame is not in it.
# SINDRI is the build under test (default: the installed one). --count-tmux puts a wrapper in front of tmux and counts
# the tmux processes Sindri starts while the keys go in; the wrapper slows them, so don't compare its times.
# Needs python3 with 'websockets', tmux. Exit 0 measured, 1 a key was lost or swapped, 2 the run could not be made.
set -euo pipefail

SINDRI="${SINDRI:-$HOME/.agentic-workflow/bin/cs/current/sindri}"
[ -x "$SINDRI" ] || { echo "typing-lag: SINDRI is not a program" >&2; exit 2; }
command -v tmux >/dev/null || { echo "typing-lag: tmux is missing" >&2; exit 2; }
python3 -c 'import websockets' 2>/dev/null || { echo "typing-lag: python3 needs 'websockets'" >&2; exit 2; }
exec python3 "$(dirname "${BASH_SOURCE[0]}")/lib/typing-lag.py" "$SINDRI" "$@"
