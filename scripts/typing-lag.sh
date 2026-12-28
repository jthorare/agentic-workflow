#!/usr/bin/env bash
# scripts/typing-lag.sh — how long a typed key takes to come back as a picture of the terminal (issue 5742).
#
#   typing-lag.sh [--panes N] [--keys N] [--rate N] [--count-tmux | --app]
#
# It starts a scratch Sindri (a temp home, its own tmux server), opens N terminal WebSockets (1 by default), types
# into the first and prints p50 and p95, the lost and the swapped keys. The other panes write a line 5 times a second
# and are open as panes on screen without focus.
# Two parts are timed: key to the pane's program (socket, server, tmux), and the program to the frame (tmux, capture,
# socket). The app's drawing of the frame is not in it.
# --app measures the app instead: it starts sindri-ui (AW_SINDRI_UI, else next to SINDRI) under xvfb-run, opens the
# measured session on the Agents page and presses Enter; the app's probe (AW_SINDRI_TERMINAL_LATENCY) times key to
# paint. One pane only. The scratch Sindri lists this computer's other agents; the script opens its own row only.
# SINDRI is the build under test (default: the installed one). --count-tmux puts a wrapper in front of tmux and counts
# the tmux processes Sindri starts while the keys go in; the wrapper slows them, so don't compare its times.
# Needs tmux, and python3 with 'websockets' or uv (uv then fetches it). --app needs xvfb-run, so it runs on Linux only.
# It never touches another tmux server or agent: its sessions are on its own scratch Sindri's socket. Exit 0 measured, 1 a key was lost or swapped, 2 the run could not be made.
set -euo pipefail

SINDRI="${SINDRI:-$HOME/.agentic-workflow/bin/cs/current/sindri}"
[ -x "$SINDRI" ] || { echo "typing-lag: SINDRI is not a program" >&2; exit 2; }
command -v tmux >/dev/null || { echo "typing-lag: tmux is missing" >&2; exit 2; }
run=(python3)
if ! python3 -c 'import websockets' 2>/dev/null; then
  command -v uv >/dev/null || { echo "typing-lag: python3 needs 'websockets', or install uv" >&2; exit 2; }
  run=(uv run --no-project --with websockets python)
fi
exec "${run[@]}" "$(dirname "${BASH_SOURCE[0]}")/lib/typing-lag.py" "$SINDRI" "$@"
