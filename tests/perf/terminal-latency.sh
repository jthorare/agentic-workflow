#!/usr/bin/env bash
# tests/perf/terminal-latency.sh idle|flood [keys] — key to paint in the real app, against a scratch Sindri and a private tmux server.
# Nine panes: 'echo' runs cat and gets the keys; 'f1'..'f8' run cat (idle) or yes (flood). The collector reads a made-up /proc that
# names those panes, so it never sees the box's real sessions. Needs a built Aw.Sindri.Cli, Aw.Sindri.Host, Aw.Sindri.Ui.Desktop and Aw.UiDriver.Cli,
# and xvfb-run when there is no display. Prints p50/p95/p99 in milliseconds; the samples stay in <run>/latency.txt.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
mode="${1:-idle}"; keys="${2:-200}"
[[ "$mode" == idle || "$mode" == flood ]] || { echo "usage: terminal-latency.sh idle|flood [keys]" >&2; exit 2; }
run="$(mktemp -d "${TMPDIR:-/tmp}/term-latency.XXXXXX")"
host="${TERM_LATENCY_HOST:-$ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri}"   # another build of serve, to compare two
ui="$(ls "$ROOT"/artifacts/bin/Aw.Sindri.Ui.Desktop/debug/sindri-ui 2>/dev/null | head -1)"
driver="$(ls "$ROOT"/artifacts/bin/Aw.UiDriver.Cli/debug/aw-ui-driver 2>/dev/null | head -1)"
[ -x "$host" ] && [ -x "$ui" ] && [ -x "$driver" ] || { echo "build the host, the desktop app and the driver first" >&2; exit 2; }

unset TMUX TMUX_PANE
export TMUX_TMPDIR="$run/tmux" AW_SINDRI_HOME="$run/sindri" AW_STATE_DIR="$run/state" AW_UI_DRIVER_DIR="$run/driver"
export AW_SESSIONS_PROC_ROOT="$run/proc" AW_SESSIONS_CLAUDE_DIR="$run/claude" AW_FLEET_DIR="$run/fleet" AW_LAUNCHER_CONFIG="$run/launcher.json"
mkdir -p "$TMUX_TMPDIR" "$AW_SINDRI_HOME/profile" "$AW_STATE_DIR" "$AW_UI_DRIVER_DIR" "$run/proc/net" "$run/claude" "$run/fleet" "$run/bin"
# the pinned temporal CLI is read from the state dir, so the scratch one points at the box's download
mkdir -p "$AW_STATE_DIR/cache"; ln -s "$HOME/.agentic-workflow/cache/bin" "$AW_STATE_DIR/cache/bin"
chmod 700 "$run/fleet"; : > "$run/fleet/.aw-fleet"; printf '{"schema":1}\n' > "$AW_LAUNCHER_CONFIG"
for agent in claude codex cursor-agent; do printf '#!/bin/sh\nexit 1\n' > "$run/bin/$agent"; chmod +x "$run/bin/$agent"; done
export PATH="$run/bin:$PATH"
printf 'schemaVersion: 1\nuser: fixture\nservices:\n  heartbeat: { every: 5s }\napi: { port: 0 }\ncontext:\n  labeling: { enabled: false }\n' > "$AW_SINDRI_HOME/profile/profile.yaml"

T=(tmux -L perf -f /dev/null)
ui_pid=""
cleanup() {
  set +e
  # the app runs in its own process group (xvfb-run, Xvfb and the app), so only what this run started is stopped
  [ -z "$ui_pid" ] || kill -- "-$ui_pid" 2>/dev/null || true
  SINDRI="$host" "$ROOT/scripts/sindri-prove.sh" human stop >/dev/null 2>&1 || true
  tmux -S "$TMUX_TMPDIR/tmux-$(id -u)/perf" kill-server 2>/dev/null || true
}
trap cleanup EXIT

busy=cat; [ "$mode" = flood ] && busy=yes
"${T[@]}" new-session -d -s echo -x 120 -y 36 cat
for i in 1 2 3 4 5 6 7 8; do "${T[@]}" new-session -d -s "f$i" -x 120 -y 36 "$busy"; done
server="$("${T[@]}" display-message -p '#{pid}')"
socket="$("${T[@]}" display-message -p '#{socket_path}')"
uid="$(id -u)"

# A /proc entry: pid, parent, name, start ticks.
proc() {
  local d="$run/proc/$1"; mkdir -p "$d/fd"
  printf 'Name:\t%s\nPid:\t%s\nPPid:\t%s\nUid:\t%s\t%s\t%s\t%s\n' "$3" "$1" "$2" "$uid" "$uid" "$uid" "$uid" > "$d/status"
  printf '%s (%s) S %s %s %s 34816 %s 4194304 0 0 0 0 0 0 0 0 20 0 1 0 %s%s\n' "$1" "$3" "$2" "$1" "$1" "$1" "$4" "$(printf ' 0%.0s' {1..30})" > "$d/stat"
  ln -sfn /nonexistent-fixture-root/home/dev/repo "$d/cwd"
}
proc "$server" 1 "tmux: server" 100
printf 'tmux\0-L\0perf\0new-session\0' > "$run/proc/$server/cmdline"; : > "$run/proc/$server/environ"
ln -s "socket:[880001]" "$run/proc/$server/fd/3"
printf 'Num       RefCount Protocol Flags    Type St Inode Path\n0000000000000000: 00000002 00000000 00010000 0001 01 880001 %s\n' "$socket" > "$run/proc/net/unix"
n=0
while read -r name pane pid; do
  n=$((n + 1))
  proc "$pid" "$server" claude "$((2000 + n))"
  printf 'claude\0' > "$run/proc/$pid/cmdline"
  printf 'TMUX=%s,%s,0\0TMUX_PANE=%s\0' "$socket" "$server" "$pane" > "$run/proc/$pid/environ"
  ln -s /nonexistent-fixture-root/home/dev/.local/share/claude/versions/2.1.301/claude "$run/proc/$pid/exe"
  printf '{"pid":%s,"sessionId":"eeeeeeee-0000-4000-8000-%012d","cwd":"/nonexistent-fixture-root/home/dev/repo","startedAt":1760000000000,"procStart":"%s","version":"2.1.301","kind":"interactive","entrypoint":"cli","name":"%s","nameSource":"user","status":"idle","statusUpdatedAt":1760000100000,"updatedAt":1760000100000,"pidDomain":"host","peerProtocol":1}\n' \
    "$pid" "$n" "$((2000 + n))" "$name" > "$run/claude/$pid.json"
done < <("${T[@]}" list-panes -a -F '#{session_name} #{pane_id} #{pane_pid}')

SINDRI="$host" "$ROOT/scripts/sindri-prove.sh" human --headless
# Without the private TMUX_TMPDIR a scratch Sindri shares the 'sindri-launch' server, where "restart Mate" stops the real one. So
# serve's own environment is read back before anything is driven (the app inherits this shell's, checked the same way below).
private_tmux() {
  tr '\0' '\n' < "/proc/$1/environ" | grep -qxF "TMUX_TMPDIR=$TMUX_TMPDIR" || { echo "pid $1 does not use the private TMUX_TMPDIR: stopping" >&2; exit 2; }
}
serve_pid="$(jq -r '.pid' "$AW_SINDRI_HOME/control.json")"
private_tmux "$serve_pid"
export AW_SINDRI_TERMINAL_LATENCY="$run/latency.txt"
wrap=(); [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] || wrap=(xvfb-run -a)
AW_UI_DRIVER=1 setsid "${wrap[@]}" "$ui" > "$run/ui.log" 2>&1 &
ui_pid=$!
"$driver" ready >/dev/null
private_tmux "$(jq -r '.pid' "$AW_UI_DRIVER_DIR/driver.json")"
echo "run: $run  server pid: $server  ui pid: $ui_pid  keys: $keys  mode: $mode  load: $(cut -d' ' -f1-3 /proc/loadavg)"
[ -z "${TERM_LATENCY_SETUP_ONLY:-}" ] || { "$driver" tree > "$run/tree.txt"; echo "setup only: the app tree is in $run/tree.txt; drive $AW_UI_DRIVER_DIR by hand, then press Enter"; read -r _ || true; exit 0; }
"$driver" click --name "${TERM_LATENCY_NAV:-Agents}" >/dev/null
"$driver" wait-for --contains echo >/dev/null
"$driver" click --type Button --name "Claude Code, echo, idle, tmux · echo" >/dev/null
"$driver" wait-for --name Terminal >/dev/null
"$driver" key --chord F6 --name Terminal >/dev/null   # opening a pane only looks; F6 types in it
sleep 2
for ((i = 0; i < keys; i++)); do "$driver" key --chord Up --name Terminal >/dev/null; sleep 0.4; done
sleep 2
load="$(cut -d' ' -f1-3 /proc/loadavg)"
awk '{print $3}' "$run/latency.txt" | sort -n | awk -v load="$load" -v mode="$mode" '{a[NR]=$1} END {if (!NR) {print "no samples"; exit 1}
  printf "%s: n=%d p50=%.1f p95=%.1f p99=%.1f max=%.1f ms, load %s\n", mode, NR, a[int(NR*0.5+0.999)], a[int(NR*0.95+0.999)], a[int(NR*0.99+0.999)], a[NR], load}'
