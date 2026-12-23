#!/usr/bin/env bash
# tests/ui-checks/phone-e2e.sh — the phone app end to end, as far as Linux can take it. The real phone screens (phone-host: the
# iPhone head's composition with stand-ins for Keychain, Secure Enclave and Face ID) run in a 390 x 844 window on this run's own
# Xvfb. They talk to two real `sindri serve`s over a scratch sshd each, on loopback, as this user. How to run it, what each step
# checks and what it can't check: docs/testing/phone-e2e.md. By hand only, on a dev box, never on CI.
#
#   tests/ui-checks/phone-e2e.sh [--build] [--timeout SECS] [--out DIR]
#     --build          build the phone host, sindri and aw-ui-driver first (debug), through `heavy --light` when it is installed
#     --timeout SECS   the wall-clock limit of the walk (default 1500): at the limit it is stopped, exit 124
#     --out DIR        the pictures, logs, pids.txt and results.txt go to DIR/run-1 (default: a new temp folder)
#
# It checks the programs it needs, then runs itself under tests/ui-checks/run-e2e.sh, which makes and removes the scratch folder,
# holds the time limit, stops what is left by pid and prints one line per process the walk started.
# It never touches ~/.ssh, the system sshd, a real password, the owner's Sindri, tmux server or display, and calls no model, GitHub or Linear.
# The pictures hold no real name: sshd sees a passwd file that calls this user "alex", every host is 127.0.0.1, and each Sindri
# lists only the sessions of its own tmux folder (launcher.json: sessions.scope own).
#
# Exit:  0 every step passed; 1 a step failed; 2 the setup broke or the arguments are wrong; 3 a process outlived the walk;
#        4 a program is missing (each one is named); 5 not run: this sindri has no remote access; 124 the time limit; 130, 143, 129 stopped by INT, TERM, HUP.
# Env:   SINDRI, AW_UI_DRIVER_BIN, PHONE_E2E_HOST (aw-phone-host.dll) name other builds; PHONE_E2E_SWITCHES (default 10);
#        PHONE_E2E_SETTLE (default 0); BOARD_E2E_FAIL_AT and BOARD_E2E_KEEP_HOME as in e2e-lib.sh. Linux only.
set -uo pipefail
unset TMUX

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
export SINDRI="${SINDRI:-$ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri}"
export AW_UI_DRIVER_BIN="${AW_UI_DRIVER_BIN:-$ROOT/artifacts/bin/Aw.UiDriver.Cli/debug/aw-ui-driver}"
export PHONE_E2E_HOST="${PHONE_E2E_HOST:-$ROOT/artifacts/bin/PhoneHost.Testing/debug/aw-phone-host.dll}"
REAL_STATE="${AW_STATE_DIR:-$HOME/.agentic-workflow}"

find_sshd() { local p; for p in "$(command -v sshd)" /usr/sbin/sshd /usr/bin/sshd /snap/core24/current/usr/sbin/sshd; do [ -x "$p" ] && echo "$p" && return 0; done; return 1; }
find_dotnet() { local p; for p in "${DOTNET_ROOT:-/nonexistent}/dotnet" "$(command -v dotnet)" "$HOME/.dotnet/dotnet"; do [ -x "$p" ] && readlink -f "$p" && return 0; done; return 1; }
temporal_pin() { awk '$1 == "temporal" { print $2; exit }' "$ROOT/binaries.lock"; }

# Every program at once, so one run names all that is missing. Nothing is installed.
missing_programs() {
  local name
  for name in Xvfb bwrap tmux jq curl python3 ssh-keygen setsid timeout getent; do
    command -v "$name" > /dev/null 2>&1 || echo "$name"
  done
  find_sshd > /dev/null || echo "sshd (the program only; no ssh service has to run)"
  find_dotnet > /dev/null || echo "dotnet"
  [ -x "$REAL_STATE/cache/bin/temporal-$(temporal_pin)/temporal" ] || echo "temporal $(temporal_pin) (scripts/binaries-lock.sh fetch temporal)"
}

launch() {
  local build=0 limit=1500 out="" gone project heavy args
  while [ $# -gt 0 ]; do
    case "$1" in
      --build) build=1; shift ;;
      --timeout) [ $# -ge 2 ] || { echo "phone-e2e: --timeout needs seconds" >&2; exit 2; }; limit="$2"; shift 2 ;;
      --out) [ $# -ge 2 ] || { echo "phone-e2e: --out needs a folder" >&2; exit 2; }; out="$2"; shift 2 ;;
      -h | --help) sed -n '2,/^set -/p' "${BASH_SOURCE[0]}" | sed '$d; s/^# \{0,1\}//'; exit 0 ;;
      *) echo "phone-e2e: unknown option $1 (--build, --timeout SECS, --out DIR)" >&2; exit 2 ;;
    esac
  done
  [ -r /proc/self/stat ] || { echo "phone-e2e: Linux only (it reads /proc)" >&2; exit 2; }
  gone="$(missing_programs)"
  if [ -n "$gone" ]; then
    printf 'phone-e2e: missing: %s\n' "$gone" | sed '2,$s/^/phone-e2e: missing: /' >&2
    exit 4
  fi
  if [ "$build" = 1 ]; then
    heavy="${AW_HEAVY:-$REAL_STATE/bin-r1b/heavy}"
    for project in tests/ui-checks/phone-host src/Sindri/Aw.Sindri.Host src/UiDriver/Aw.UiDriver.Cli; do
      echo "phone-e2e: building $project" >&2
      if [ -x "$heavy" ]; then "$heavy" --light dotnet build "$ROOT/$project" -nologo -v q >&2; else dotnet build "$ROOT/$project" -nologo -v q >&2; fi \
        || { echo "phone-e2e: the build of $project failed" >&2; exit 2; }
    done
  fi
  for project in "$SINDRI" "$AW_UI_DRIVER_BIN" "$PHONE_E2E_HOST"; do
    [ -f "$project" ] || { echo "phone-e2e: no build at $project (run with --build)" >&2; exit 2; }
  done
  args=(--timeout "$limit")
  [ -z "$out" ] || args+=(--out "$out")
  export PHONE_E2E_INNER=1
  exec "$HERE/run-e2e.sh" "${args[@]}" -- bash "$HERE/phone-e2e.sh"
}
[ "${PHONE_E2E_INNER:-}" = 1 ] || launch "$@"

# --- the walk itself, under run-e2e.sh ------------------------------------------------------------------------------
# shellcheck source=e2e-lib.sh
source "$HERE/e2e-lib.sh"
SSHD="$(find_sshd)"
DOTNET="$(find_dotnet)"
DOTNET_ROOT="$(dirname "$DOTNET")"
export DOTNET_ROOT
DRIVER="$AW_UI_DRIVER_BIN"
# What a caller's own lane or Sindri would hand down: it would point the scratch Sindris at real sessions.
unset AW_FLEET_DIR AW_FLEET_DISABLE AW_LAUNCHER_CONFIG AW_SESSIONS_PROC_ROOT AW_SESSIONS_CLAUDE_DIR AW_META_TEAM AW_META_DIR AW_META_LANE \
  AW_SINDRI_CHILD AW_SINDRI_LAUNCH AW_JUDGE_CHILD REX_BLOCK TMUX_PANE

e2e_init phone-e2e

# built_from <file>: the commit checked out where that build lies, "+changes" when tracked files differ from it. A build older than its checkout can't be told.
built_from() {
  local dir commit
  dir="$(dirname "$1")"
  commit="$(git -C "$dir" rev-parse HEAD 2> /dev/null)" || { echo "no git checkout"; return 0; }
  git -C "$dir" diff --quiet HEAD -- "$(git -C "$dir" rev-parse --show-toplevel)" 2> /dev/null || commit="$commit+changes"
  echo "$commit"
}
{
  echo "phone app: $(built_from "$PHONE_E2E_HOST")"
  echo "sindri:    $(built_from "$SINDRI")"
  echo "load:      $(cut -d' ' -f1-3 /proc/loadavg), $(nproc) cores"
} | tee -a "$E2E_RESULTS"

# Two computers of this run's own: each one's HOME, Sindri home, state folder and tmux sockets are inside the scratch folder.
PHONE_USER=alex
bwrap --dev-bind / / true 2> /dev/null || setup_fail "bwrap can't start here (user namespaces are off?); it gives sshd the sample user name"
{
  getent passwd | awk -F: -v u="$(id -u)" -v n="$PHONE_USER" '$3 != u && $1 != n'
  echo "$PHONE_USER:x:$(id -u):$(id -g)::/nonexistent:/bin/sh"
} > "$E2E_SCRATCH/passwd"
free_port() { python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1",0)); print(s.getsockname()[1])'; }

# make_computer <dir> <sindri home>: folders, the `sindri` that ssh runs, and the sshd's config. Sets nothing in this shell.
make_computer() {
  local box="$1" sindri_home="$2" port remote ssh_port
  mkdir -p "$box/home/.ssh" "$box/state/cache" "$box/ssh-stubs" "$box/sshd" "$sindri_home/tmux" || return 1
  chmod 700 "$sindri_home/tmux"
  # Only the pinned Temporal program is shared with the real state folder; every other cache is the run's own.
  ln -s "$REAL_STATE/cache/bin" "$box/state/cache/bin"
  # Without it the Wall would show, and photograph, every agent session of this box.
  printf '{"schema":1,"sessions":{"scope":"own"}}\n' > "$box/state/launcher.json"
  port="$(free_port)" remote="$(free_port)" ssh_port="$(free_port)"
  echo "$ssh_port" > "$box/ssh-port"
  cat > "$box/env" <<ENV
export HOME='$box/home' AW_SINDRI_HOME='$sindri_home' AW_STATE_DIR='$box/state' TMUX_TMPDIR='$sindri_home/tmux'
export AW_SINDRI_PORT='$port' AW_SINDRI_REMOTE_PORT='$remote'
ENV
  # While the file `slow` exists the two commands wait, only to hold the Connecting screen long enough to photograph it.
  cat > "$box/ssh-stubs/sindri" <<STUB
#!/bin/sh
. '$box/env'
export DOTNET_ROOT='$DOTNET_ROOT' AW_RUN_GUARD='${AW_RUN_GUARD:-}'
if [ -e '$box/slow' ]; then
  case "\$*" in "remote status --json") sleep 3 ;; "remote pair --json") : > '$box/pairing'; sleep 4 ;; esac
fi
exec '$SINDRI' "\$@"
STUB
  chmod +x "$box/ssh-stubs/sindri"
  ssh-keygen -q -t ed25519 -N '' -f "$box/sshd/host_key" || return 1
  : > "$box/home/.ssh/authorized_keys"
  cat > "$box/sshd/config" <<CONF
Port $ssh_port
ListenAddress 127.0.0.1
HostKey $box/sshd/host_key
PidFile none
AuthorizedKeysFile $box/home/.ssh/authorized_keys
UsePAM no
StrictModes no
PasswordAuthentication no
KbdInteractiveAuthentication no
LogLevel VERBOSE
ForceCommand /usr/bin/env -i SSH_CONNECTION="\$SSH_CONNECTION" HOME=$box/home PATH=$box/ssh-stubs:$OUT/stub-bin:/usr/bin:/bin /bin/sh -c "\$SSH_ORIGINAL_COMMAND"
CONF
}

BOX="$E2E_SCRATCH/box"
BOX2="$E2E_SCRATCH/box2"
HOME2="$E2E_SCRATCH/sindri2"
make_computer "$BOX" "$AW_SINDRI_HOME" || setup_fail "no first scratch computer"
make_computer "$BOX2" "$HOME2" || setup_fail "no second scratch computer"
# This shell is the person at the first computer.
# shellcheck disable=SC1091
. "$BOX/env"
SSH_PORT="$(cat "$BOX/ssh-port")"
# Both Sindris read their agents' usage from this stand-in, never from the aw-meta of the box: one made-up agent is out until a made-up time.
OUT_OF_USAGE="demo-agent: stopped at its weekly limit, resets Jan 2 03:04 UTC"
cat > "$BOX/aw-meta" <<'META'
#!/bin/sh
case "$1" in
  lanes-context) echo '{"lanes":[]}' ;;
  status) echo '{"lanes":[],"mergeQueue":[]}' ;;
  usage) echo '{"subjects":[{"subject":"demo-agent","state":"Limited","kind":"Weekly","resetsAt":"2030-01-02T03:04:00Z"}]}' ;;
  team-list) echo '{"teams":[]}' ;;
  *) exit 2 ;;
esac
META
chmod +x "$BOX/aw-meta"
export AW_SINDRI_AW_META="$BOX/aw-meta"

# The Mate: Sindri starts `claude --mcp-config ...` for it. That one call gets a shell loop, which writes its pid down, prints on demand as the Wall's sessions do
# and ends when the file mate.quit appears; every other call of `claude` still goes to the recording stub.
mv -- "$OUT/stub-bin/claude" "$OUT/stub-bin/claude.record"
cat > "$OUT/stub-bin/claude" <<STUB
#!/bin/bash
case " \$* " in *" --mcp-config "*) ;; *) exec "$OUT/stub-bin/claude.record" "\$@" ;; esac
exec bash --noprofile --norc "$E2E_SCRATCH/mate.sh"
STUB
cat > "$E2E_SCRATCH/mate.sh" <<MATE
dir='$E2E_SCRATCH'
MATE
cat >> "$E2E_SCRATCH/mate.sh" <<'MATE'
echo "$$" >> "$dir/mate.pids"
printf '\033[2J\033[HThe stand-in Mate, start %s\n' "$(wc -l < "$dir/mate.pids")"
while [ ! -e "$dir/mate.quit" ]; do
  if [ -e "$dir/mate.more" ]; then
    colour="$(cat "$dir/mate.more")"
    rm -f -- "$dir/mate.more"
    printf 'the Mate says hello\n\033[48;2;%sm%30s\033[0m\n' "$colour" ""
  fi
  sleep 0.2
done
MATE
chmod +x "$OUT/stub-bin/claude"
# Sindri hosts its Mate in Rex when Rex answers, and a restart stops every Rex session named sindri-mate: on a real box that is the owner's Mate.
# Sindri takes the first `rex` on PATH, so this one, which never answers, keeps the Mate in the walk's own tmux.
printf '#!/bin/sh\nexit 1\n' > "$OUT/stub-bin/rex" && chmod +x "$OUT/stub-bin/rex"
[ "$(command -v rex)" = "$OUT/stub-bin/rex" ] || setup_fail "the stand-in for rex isn't first on PATH"

cli() { timeout 60 "$SINDRI" "$@"; }
# on_second <command...>: the same as the person at the second computer.
on_second() { (. "$BOX2/env" && "$@"); }

# sshd_start <dir>: sets STARTED. bwrap only swaps /etc/passwd; the pid stays visible to this shell.
sshd_start() {
  local box="$1" port
  port="$(cat "$box/ssh-port")"
  bwrap --die-with-parent --dev-bind / / --ro-bind "$E2E_SCRATCH/passwd" /etc/passwd -- "$SSHD" -D -f "$box/sshd/config" -E "$OUT/sshd-${box##*/}.log" &
  STARTED=$!
  e2e_record "$STARTED" "scratch sshd ${box##*/}"
  wait_until 10 bash -c "exec 3<>/dev/tcp/127.0.0.1/$port" 2> /dev/null || return 1
  # A port that answers can be somebody else's: an sshd that lost the bind has exited by now.
  sleep 1
  kill -0 "$STARTED" 2> /dev/null
}
# Only processes below the server this run started, by parent pid.
descendants() { local c; for c in $(ps -o pid= --ppid "$1" 2> /dev/null); do echo "$c"; descendants "$c"; done; }
sshd_stop() {
  local pid="$1" all
  [ -n "$pid" ] || return 0
  all="$(descendants "$pid")"
  # shellcheck disable=SC2086 # one pid a word
  kill -KILL "$pid" $all 2> /dev/null || true
  wait "$pid" 2> /dev/null || true
}
SSHD_PID=""
SSHD2_PID=""
STARTED=""
SECOND_UP=""
WALL_TMUX_PID=""
MATE_TMUX_PID=""
phone_cleanup() {
  [ -z "$WALL_TMUX_PID" ] || kill "$WALL_TMUX_PID" 2> /dev/null || true
  [ -z "$MATE_TMUX_PID" ] || kill "$MATE_TMUX_PID" 2> /dev/null || true
  sshd_stop "$SSHD_PID"
  sshd_stop "$SSHD2_PID"
  if [ -n "$SECOND_UP" ]; then on_second cli stop > /dev/null 2>&1 || true; fi
}

# remote_support: 0 when this sindri has 'remote status' (stopped, it prints the JSON and exits 1), 1 when it refuses the command as unknown (exit 2), 3 for anything else.
remote_support() {
  local out rc
  out="$(cli remote status --json 2> "$OUT/remote-probe.log")"
  rc=$?
  jq -e 'has("listening")' > /dev/null 2>&1 <<< "$out" && return 0
  [ "$rc" = 2 ] && return 1
  return 3
}
listening() { [ "$(cli remote status --json 2> /dev/null | jq -r '.listening')" = true ]; }
now_ms() { date +%s%3N; }
# Every measured time carries the box's load: a slow step on a busy box is read differently.
load() { cut -d' ' -f1 /proc/loadavg; }

# Two agent sessions on the first computer, in a tmux server of this run (its socket is in the scratch Sindri's own tmux folder).
# No agent runs: a shell loop carries the agent's process name and reports itself through the toolkit's real fleet hook.
# Each time the file <name>.more appears it prints 30 lines and a bar in the colour the file names ("R;G;B").
write_session_script() {
  cat > "$E2E_SCRATCH/session.sh" <<'SESSION'
name="$1" provider="$2" hook="$3" more="$4"
: > "$PWD/transcript.jsonl"
for event in SessionStart UserPromptSubmit; do
  jq -nc --arg s "walk-$name" --arg e "$event" --arg c "$PWD" '{session_id:$s,hook_event_name:$e,cwd:$c,transcript_path:($c + "/transcript.jsonl")}' |
    AW_HOOK_PROVIDER="$provider" bash "$hook"
done
printf '\033[2J\033[H\033[1;32m%s\033[0m is working\n' "$name"
n=0
while :; do
  if [ -e "$more" ]; then
    colour="$(cat "$more")"
    rm -f -- "$more"
    for _ in $(seq 1 30); do n=$((n + 1)); printf '\033[36m%s\033[0m line %s\n' "$name" "$n"; done
    printf '\033[48;2;%sm%30s\033[0m\n' "$colour" ""
  fi
  sleep 0.2
done
SESSION
}
wall_session() { # <name> <hook provider> <process name>
  mkdir -p "$BOX/home/$1" || return 1
  # shellcheck disable=SC2016 # the inner bash expands them
  tmux -f /dev/null -L walk new-session -d -s "$1" -x 60 -y 30 -c "$BOX/home/$1" \
    bash --noprofile --norc -c 'exec -a "$1" bash --noprofile --norc "${@:2}"' _ "$3" "$E2E_SCRATCH/session.sh" "$1" "$2" "$ROOT/config/hooks/fleet-state.sh" "$E2E_SCRATCH/$1.more"
}
start_sessions() {
  local socket
  socket="$TMUX_TMPDIR/tmux-$(id -u)/walk"
  [ "${#socket}" -le 107 ] || { echo "the tmux socket path is longer than 107 characters: set a shorter TMPDIR ($socket)" >&2; return 1; }
  write_session_script && wall_session shop claude claude && wall_session site codex codex || return 1
  WALL_TMUX_PID="$(tmux -L walk display-message -p '#{pid}')"
  e2e_record "$WALL_TMUX_PID" "tmux server of the two sessions"
  [ -n "$WALL_TMUX_PID" ]
}

unset DISPLAY
# Wider than the window, so the pointer (the screen's middle) is not over the phone and no button photographs as hovered.
xvfb_start 1400x1000x24 || setup_fail "no Xvfb display came up"
# The server first, then the lib's cleanup with the exit code the script had.
# shellcheck disable=SC2154
trap 'rc=$?; phone_cleanup; (exit "$rc"); e2e_cleanup' EXIT
e2e_record "$XVFB_PID" "Xvfb"

remote_support
case $? in
  0) ;;
  1)
    echo "not run: this sindri has no remote access (it doesn't know 'sindri remote status'; SINDRI names another build)" | tee -a "$E2E_RESULTS" >&2
    exit 5 ;;
  *) setup_fail "'sindri remote status --json' gave neither an answer nor a usage error (see $OUT/remote-probe.log)" ;;
esac
start_sessions || setup_fail "the two sessions for the Wall didn't start"
# A computer in use has a profile; the boards can't be read without one.
cli profile init > "$OUT/profile.log" 2>&1 || setup_fail "sindri profile init (see $OUT/profile.log)"
setsid "$SINDRI" serve > "$OUT/serve.log" 2>&1 &
e2e_record "$!" "sindri serve"
wait_until 90 listening || setup_fail "the remote port never opened (see $OUT/serve.log)"
e2e_record_serve
on_second cli profile init > "$OUT/profile2.log" 2>&1 || setup_fail "sindri profile init on the second computer"
# shellcheck disable=SC1091
(. "$BOX2/env" && exec setsid "$SINDRI" serve) > "$OUT/serve2.log" 2>&1 &
e2e_record "$!" "sindri serve (second)"
SECOND_UP=1
on_second wait_until 90 listening || setup_fail "the second computer's remote port never opened (see $OUT/serve2.log)"
AW_SINDRI_HOME="$HOME2" e2e_record_serve
sshd_start "$BOX" || setup_fail "the scratch sshd didn't start"
SSHD_PID="$STARTED"
sshd_start "$BOX2" || setup_fail "the second scratch sshd didn't start"
SSHD2_PID="$STARTED"
: > "$BOX/slow"
: > "$BOX2/slow"

export PHONE_HOST_LOG="$OUT/phone.log"
: > "$PHONE_HOST_LOG"
setsid "$DOTNET" "$PHONE_E2E_HOST" > "$OUT/app.log" 2>&1 &
APP_WRAPPER_PID=$!
e2e_record "$APP_WRAPPER_PID" "phone app"
"$DRIVER" ready --wait-ms 60000 > /dev/null 2>&1 || setup_fail "the phone app's driver never answered (see $OUT/app.log)"

# --- the phone's screen -------------------------------------------------------------------------------------------
see() { d wait-for --contains "$1" --wait-ms "${2:-15000}" > /dev/null 2>&1 || miss "no '$1' on the screen"; }
tap() { sleep 0.3; d click --type Button --text "$1" > /dev/null 2>&1 || d click --type Button --name "$1" > /dev/null 2>&1 || d click --text "$1" > /dev/null 2>&1 || miss "can't tap '$1'"; }
fill() { d type --name "$1" --value "$2" --replace > /dev/null 2>&1 || miss "no field '$1'"; }
snap() { sleep 0.6; shot "$1"; }

step_unlock() { see "Sindri is locked" && snap 01-locked && tap "Unlock with Face ID" && see "Add your computer" && snap 02-no-computers; }

step_add() {
  tap "Add computer" && see "The computer's password" && fill Name studio && fill Host 127.0.0.1 && fill User "$PHONE_USER" && fill Port "$SSH_PORT" &&
    fill "The computer's password" not-a-real-password && snap 03-add-computer && tap "Add computer"
}

step_fingerprint() {
  local want shown
  see "It matches: trust this computer" && snap 04-fingerprint || return 1
  want="$(ssh-keygen -lf "$BOX/sshd/host_key.pub" | awk '{ print $2 }' | cut -d: -f2)"
  shown="$(d search --contains "SHA256:" 2> /dev/null | jq -r '.matches[0].text' | sed 's/^SHA256: //; s/ //g')"
  [ "$shown" = "$want" ] || { miss "fingerprint on screen '$shown', ssh-keygen says '$want'"; return 1; }
  tap "It matches: trust this computer"
}

# The scratch sshd takes no passwords (a user-level sshd can't check one), so this is the screen a key-only computer gives.
step_keys_only() { see "only takes keys" 30000 && snap 05-keys-only && tap "Use a key" && see "Sign in with a key" && snap 06-key-line && tap "Copy line"; }

step_sign_in() {
  local line
  line="$(sed -n 's/^copied //p' "$PHONE_HOST_LOG" | tail -n 1)"
  [ -n "$line" ] || { miss "Copy line copied nothing"; return 1; }
  printf '%s\n' "$line" >> "$BOX/home/.ssh/authorized_keys"
  tap "Connect" && see "Connecting" && see "Checking Sindri" 20000 && snap 07-connecting-signed-in
}

step_pair() {
  wait_until 30 test -e "$BOX/pairing" || { miss "the phone never ran 'sindri remote pair'"; return 1; }
  snap 08-connecting-pairing
  see "Needs You" 30000 || return 1
  DEVICE="$(cli remote status --json | jq -r '[.devices[] | select(.name == "e2e-phone" and .revokedAt == null)][0].id // empty')"
  [ -n "$DEVICE" ] || { miss "Sindri lists no paired device named e2e-phone"; return 1; }
}

seed_board() {
  local board
  board="$(prove_post /sindri/boards '{"name":"Phone walk"}' | jq -r '.board.id // empty')"
  [ -n "$board" ] || return 1
  for t in "Board auto-move never fires|Backlog" "ShellView split|To Do" "Remote port on by default|To Do"; do
    prove_post /sindri/board-cards "$(jq -nc --arg b "$board" --arg t "${t%|*}" --arg c "${t#*|}" '{board:$b,title:$t,column:$c}')" > /dev/null || return 1
  done
}

step_boards() {
  seed_board || { miss "could not make the board and cards"; return 1; }
  tap "Boards" && see "Backlog 1" 20000 && snap 09-boards || return 1
  tap "To Do 2" && see "ShellView split" && snap 10-boards-todo
}

# ask <slug> <question> [<choices as JSON>]: a workflow on the first computer whose one step asks the owner; it runs at once.
ask() {
  local spec
  spec="$(jq -nc --arg s "$1" --arg q "$2" --argjson c "${3:-null}" '{slug:$s,spec:{version:1,name:$s,nodes:[{id:"start",type:"manual",config:{}},{id:"ask",type:"ask_owner",config:({question:$q} + (if $c then {choices:$c} else {} end))}],edges:[{from:"start",to:"ask"}]}}')"
  prove_post /sindri/workflows "$spec" > "$OUT/wf-$1.json"
  { cli wf activate "$1"; cli wf run "$1" --json; } >> "$OUT/wf-run.log" 2>&1
}
Q_PORT="Which port should the remote server use?"
Q_SHIP="Ship the release?"
Q_NOTE="What should the release note say?"

needs_you() { prove_get /sindri/needs-you; }
# waits <slug>: that workflow's question is open. answered <slug>: Sindri was read and it is not.
waits() { needs_you | jq -e --arg s "question:$1@" 'any(.rows[]; .id | startswith($s))' > /dev/null 2>&1; }
answered() { needs_you | jq -e --arg s "question:$1@" '(.rows | type == "array") and all(.rows[]; .id | startswith($s) | not)' > /dev/null 2>&1; }
all_wait() { waits phone-ask && waits phone-choice && waits phone-note; }

# in_card <question> <driver search args>: the id of the first such control below that question's text. The order of the cards is not fixed.
in_card() {
  local top question="$1"
  shift
  top="$(d search --contains "$question" --limit 50 2> /dev/null | jq -r 'first(.matches[] | select(.visible)) | .y // empty')"
  [ -n "$top" ] || return 1
  d search "$@" --limit 50 2> /dev/null | jq -er --argjson top "$top" '[.matches[] | select(.visible and .y > $top)] | sort_by(.y) | .[0].id // empty'
}
# The page's problem card is the text right above its "Try again" button.
phone_problem() {
  local y
  y="$(d search --type Button --text "Try again" 2> /dev/null | jq -r 'first(.matches[] | select(.visible)) | .y // empty')"
  [ -n "$y" ] || return 0
  d search --type TextBlock --limit 200 2> /dev/null | jq -r --argjson y "$y" '[.matches[] | select(.visible and .y < $y and (.text // "") != "")] | sort_by(.y) | last | .text // empty'
}
# How many answers reached the first Sindri, taken or refused.
answer_posts() { grep -c "Executing endpoint 'HTTP: POST /sindri/workflow-runs/{run}/nodes/{node}/answer'" "$OUT/serve.log"; }
# wait_answered <slug> <posts before>: that question is answered; if not, what became of the answer.
wait_answered() {
  local says
  wait_until 30 answered "$1" && return 0
  says="$(phone_problem)"
  if [ "$(answer_posts)" -gt "$2" ]; then
    miss "the answer reached Sindri and the question '$1' is still open; the phone says: ${says:-nothing}"
  else
    miss "the answer never reached Sindri; the phone says: ${says:-nothing}"
  fi
}

# press <node id>: a real pointer press on that element, through the scratch display. The driver's own click runs the command and leaves the focus where it
# was, so a box being typed in would keep it. The app's window stands at 0,0: there is no window manager.
press() {
  local at
  at="$(d props --node-id "$1" 2> /dev/null | jq -er '.node // . | "\((.x + .width / 2) | floor) \((.y + .height / 2) | floor)"')" || return 1
  # shellcheck disable=SC2086 # two numbers
  python3 -I - $at <<'PRESS'
import ctypes, os, sys, time
x11, xtst = ctypes.CDLL("libX11.so.6"), ctypes.CDLL("libXtst.so.6")
x11.XOpenDisplay.restype = ctypes.c_void_p
display = ctypes.c_void_p(x11.XOpenDisplay(os.environ["DISPLAY"].encode()))
if not display:
    sys.exit(1)
xtst.XTestFakeMotionEvent(display, -1, int(sys.argv[1]), int(sys.argv[2]), 0)
x11.XSync(display, 0)
time.sleep(0.2)
for down in (1, 0):
    xtst.XTestFakeButtonEvent(display, 1, down, 0)
    x11.XSync(display, 0)
    time.sleep(0.08)
xtst.XTestFakeMotionEvent(display, -1, 1300, 950, 0)
x11.XSync(display, 0)
PRESS
}
# card_gone <question>: a read of the screen worked and the question is not on it.
card_gone() { d search --contains "$1" --limit 50 2> /dev/null | jq -e '(.matches | type == "array") and all(.matches[]; .visible | not)' > /dev/null 2>&1; }
# answered_card_goes <ms when Sindri had the answer>: the card must leave by itself. If it stays 20 s, leaving the tab says whether that frees it.
answered_card_goes() {
  if wait_until 20 card_gone "$Q_PORT"; then
    echo "the answered card left $(($(now_ms) - $1)) ms after Sindri had the answer (load $(load))" | tee -a "$E2E_RESULTS"
    return 0
  fi
  snap 13-answered-card-stays
  tap "Boards"; sleep 1; tap "Needs You"; sleep 1
  if card_gone "$Q_PORT"; then miss "the answered card was still there after 20 s; it left once the tab was changed"; else miss "the answered card was still there after 20 s and after a change of tab"; fi
}

step_needs_you() {
  local box send posts rc=0
  ask phone-ask "$Q_PORT"
  ask phone-choice "$Q_SHIP" '["yes","no"]'
  ask phone-note "$Q_NOTE"
  wait_until 60 all_wait || { miss "the three workflow questions never reached GET /sindri/needs-you (see $OUT/wf-run.log)"; return 1; }
  needs_you > "$OUT/needs-you.json"
  tap "Needs You" && see "$Q_PORT" 20000 && see "$Q_SHIP" 20000 && see "$Q_NOTE" 20000 && snap 11-needs-you || return 1
  box="$(in_card "$Q_PORT" --type TextBox)" || { miss "no answer box under '$Q_PORT'"; return 1; }
  d type --node-id "$box" --value "Use 7411" --replace > /dev/null 2>&1 || { miss "can't type in the answer box"; return 1; }
  snap 12-needs-you-typed
  posts="$(answer_posts)"
  send="$(in_card "$Q_PORT" --type Button --text "Send answer")" || { miss "no 'Send answer' under '$Q_PORT'"; return 1; }
  press "$send" || { miss "can't tap 'Send answer'"; return 1; }
  wait_answered phone-ask "$posts" || return 1
  answered_card_goes "$(now_ms)" || rc=1
  { waits phone-choice && waits phone-note; } || { miss "another question was answered too"; return 1; }
  snap 13-needs-you-answered
  grep -q '^owner-check' <(tail -n 3 "$PHONE_HOST_LOG") || { miss "a yes-capable answer didn't ask for the owner"; return 1; }
  return "$rc"
}

step_needs_you_choice() {
  local yes posts
  see "$Q_SHIP" 5000 || return 1
  yes="$(in_card "$Q_SHIP" --type TextBlock --text yes)" || { miss "the question with choices 'yes' / 'no' shows no button to pick one"; return 1; }
  snap 20-choices
  posts="$(answer_posts)"
  d click --node-id "$yes" > /dev/null 2>&1 || { miss "can't tap 'yes'"; return 1; }
  wait_answered phone-choice "$posts" && snap 20-choice-answered
}

# Half an answer, then an event on that computer. The last part is typed without naming a box, so it only lands if the box kept the focus.
step_typing_survives_event() {
  local box
  box="$(in_card "$Q_NOTE" --type TextBox)" || { miss "no answer box under '$Q_NOTE'"; return 1; }
  d type --node-id "$box" --value "Half an ans" --replace > /dev/null 2>&1 || { miss "can't type in the answer box"; return 1; }
  ask phone-second "Which day do we ship?"
  see "Which day do we ship?" 30000 || return 1
  d type --value "wer" > /dev/null 2>&1 || { snap 19-focus-lost; miss "after the second question arrived the answer box no longer has the focus"; return 1; }
  snap 19-typed-across-event
  d search --type TextBox --contains "Half an answer" 2> /dev/null | jq -e '.total > 0' > /dev/null || { miss "the answer box doesn't hold 'Half an answer' after the second question arrived"; return 1; }
}

# --- the open Duo -------------------------------------------------------------------------------------------------
# From 700 points on, a tab with a list shows the list and only the picked item. 866 x 669 is what the open phone leaves for the app.
duo_open() { d window --width 866 --height 669 > /dev/null 2>&1 || { miss "can't open the phone (window size)"; return 1; }; }
duo_close() { d window --width 390 --height 844 > /dev/null 2>&1 || { miss "can't close the phone (window size)"; return 1; }; }
# The row of a question in the list: a button whose spoken name begins with the question.
row_of() { d search --type Button --limit 100 2> /dev/null | jq -er --arg q "$1," 'first(.matches[] | select(.visible and ((.name // "") | startswith($q)))) | .id'; }
row_is_on() { d search --type Button --limit 100 2> /dev/null | jq -e --arg q "$1," 'any(.matches[]; .visible and ((.name // "") | (startswith($q) and endswith(", selected"))))' > /dev/null; }
boxes() { d search --type TextBox --limit 50 2> /dev/null | jq -r '[.matches[] | select(.visible)] | length'; }
one_box() { [ "$(boxes)" = 1 ]; }
note_kept() { d search --type TextBox --contains "Half an answer" 2> /dev/null | jq -e 'any(.matches[]; .visible)' > /dev/null; }
# Runs right after the half-typed answer: opening, picking another question and closing must not lose it.
duo_needs_you() {
  local row
  duo_open || return 1
  wait_until 10 row_is_on "$Q_NOTE" || { miss "opened, the question being answered isn't the picked one"; return 1; }
  wait_until 5 one_box || { miss "opened, $(boxes) answer boxes show instead of the picked question's one"; return 1; }
  note_kept || { miss "opening the phone lost the half-typed answer"; return 1; }
  snap 32-open-needs-you
  row="$(row_of "Which day do we ship?")" && d click --node-id "$row" > /dev/null 2>&1 || { miss "can't pick another question in the list"; return 1; }
  wait_until 10 row_is_on "Which day do we ship?" || { miss "the tapped question isn't the picked one"; return 1; }
  ! note_kept || { miss "the other question shows the first one's text"; return 1; }
  snap 32-open-other-question
  row="$(row_of "$Q_NOTE")" && d click --node-id "$row" > /dev/null 2>&1 || { miss "can't go back to the first question"; return 1; }
  wait_until 10 note_kept || { miss "picking another question lost the half-typed answer"; return 1; }
}
duo_boards() {
  local row
  tap "Boards" && see "Backlog 1" 20000 && tap "To Do 2" || return 1
  row="$(row_of "ShellView split")" && d click --node-id "$row" > /dev/null 2>&1 || { miss "no row for 'ShellView split' in the open Boards list"; return 1; }
  wait_until 10 row_is_on "ShellView split" || { miss "the tapped card isn't the picked one"; return 1; }
  snap 33-open-boards
}
step_duo() {
  local rc=0
  { duo_needs_you && duo_boards; } || { rc=1; snap 34-open-failed; }
  duo_close || return 1
  tap "Needs You" || return 1
  [ "$rc" = 0 ] || return 1
  wait_until 10 note_kept || { miss "closing the phone lost the half-typed answer"; return 1; }
  snap 35-closed-again
}

# A card opens as its own page; a move from there reaches Sindri. After S21, which counts the cards of both columns.
card_in() { prove_get /sindri/boards | jq -r '.boards[]?.id // .[]?.id' 2> /dev/null | while read -r b; do prove_get "/sindri/boards/$b"; done | jq -se --arg t "$1" --arg c "$2" 'any(.. | objects | select(.title? == $t); .column == $c)' > /dev/null 2>&1; }
step_card() {
  tap "Boards" && see "ShellView split" 20000 || return 1
  d search --contains "Move to" 2> /dev/null | jq -e 'any(.matches[]; .visible)' > /dev/null || tap "ShellView split" || return 1
  see "Move to" && snap 36-card-page && tap "Move to" || return 1
  snap 36-card-moves
  tap "Backlog" && wait_until 15 card_in "ShellView split" Backlog || { miss "Sindri doesn't have the card in Backlog"; return 1; }
  see "Moved to Backlog" && snap 37-card-moved
}

# --- the Wall --------------------------------------------------------------------------------------------------------
# The terminal is one picture to the driver, so the walk reads its content by colour: each print ends in a bar whose colour is used once in the walk.
# A pane without a picture is one pixel wide, and one whose stream is away is dimmed, so its colours are other ones.
pane_node() { d search --type TerminalPaneControl 2> /dev/null | jq -er 'first(.matches[] | select(.visible and .width > 50)) | .id'; }
pane_live() {
  local pane
  pane="$(pane_node)" && [ "$(d props --node-id "$pane" 2> /dev/null | jq -r '.properties.Dimmed | tostring | ascii_downcase')" = false ]
}
# pane_shows <R;G;B>: the terminal's own picture has at least 500 pixels of exactly that colour.
pane_shows() {
  local pane
  pane="$(pane_node)" || return 1
  d screenshot --node-id "$pane" --out "$E2E_SCRATCH/pane.png" > /dev/null 2>&1 || return 1
  python3 -I - "$E2E_SCRATCH/pane.png" "$1" <<'COUNT'
import struct, sys, zlib
data = open(sys.argv[1], "rb").read()
want = bytes(int(v) for v in sys.argv[2].split(";"))
at, packed = 8, b""
while at < len(data):
    size, kind = struct.unpack(">I4s", data[at:at + 8])
    body = data[at + 8:at + 8 + size]
    if kind == b"IHDR":
        width, height, depth, colour, _, _, interlace = struct.unpack(">IIBBBBB", body)
    elif kind == b"IDAT":
        packed += body
    at += size + 12
if depth != 8 or colour not in (2, 6) or interlace:
    sys.exit("the picture's PNG kind is not one this reads")
step = 4 if colour == 6 else 3
raw, stride, before, hits = zlib.decompress(packed), width * step, bytearray(width * step), 0
for y in range(height):
    mode, line = raw[y * (stride + 1)], bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
    for x in range(stride):
        left = line[x - step] if x >= step else 0
        up, corner = before[x], before[x - step] if x >= step else 0
        if mode == 1: add = left
        elif mode == 2: add = up
        elif mode == 3: add = (left + up) // 2
        elif mode == 4:
            guess = left + up - corner
            add = min((left, up, corner), key=lambda v: abs(guess - v))
        else: add = 0
        line[x] = (line[x] + add) & 255
    hits += sum(1 for x in range(0, stride, step) if line[x:x + 3] == want)
    before = line
sys.exit(0 if hits >= 500 else 1)
COUNT
}
# terminal_follows <session> <seconds>: the terminal comes up, and shows what that session prints after that.
PRINTS=0
terminal_follows() {
  local began colour
  wait_until "$2" pane_live || { miss "no live picture of a terminal within $2 s"; return 1; }
  PRINTS=$((PRINTS + 1))
  colour="201;$((40 + PRINTS * 20));77"
  ! pane_shows "$colour" || { miss "the colour $colour is on the terminal before '$1' printed it"; return 1; }
  printf '%s' "$colour" > "$E2E_SCRATCH/$1.next" && began="$(now_ms)" && mv -f -- "$E2E_SCRATCH/$1.next" "$E2E_SCRATCH/$1.more"
  wait_until 15 pane_shows "$colour" || { miss "what '$1' printed didn't show in the terminal on the phone within 15 s"; return 1; }
  echo "the terminal showed what '$1' printed after $(($(now_ms) - began)) ms (load $(load))" | tee -a "$E2E_RESULTS"
}

step_wall() {
  tap "Wall" && see "Claude Code" 20000 && see "Codex" 20000 || return 1
  tap "Claude Code" && terminal_follows shop 30 && snap 18-wall-first || return 1
  tap "Codex" && terminal_follows site 30 && snap 18-wall-second
}

# Text with a line break asks first, typed or from the clipboard. The walk types it, so it needs no clipboard program. The session's own echo shows what arrived.
in_session() { tmux -L walk capture-pane -p -t "$1" | grep -qF "$2"; }
offer_lines() {
  d type --value "$1"$'\n'"$2" > /dev/null 2>&1 || { miss "can't type into the terminal"; return 1; }
  see "Paste 2 lines? It starts with \"$1\"." 10000 || return 1
  sleep 1
  ! in_session site "$1" || { miss "the lines went to the computer before the answer"; return 1; }
}
step_paste() {
  tap "Wall" && see "Codex" 20000 && tap "Codex" || return 1
  wait_until 30 pane_live || { miss "no live terminal to type into"; return 1; }
  tap "Type" && d type --value "typed-one" > /dev/null 2>&1 || { miss "can't type into the terminal"; return 1; }
  wait_until 10 in_session site typed-one || { miss "a typed word didn't reach the session"; return 1; }
  offer_lines paste-no-1 paste-no-2 && snap 36-paste-question && tap "Cancel the paste" || return 1
  sleep 2
  ! in_session site paste-no || { miss "cancelled lines reached the session"; return 1; }
  offer_lines paste-yes-1 paste-yes-2 && tap "Paste the lines" || return 1
  { wait_until 10 in_session site paste-yes-1 && wait_until 10 in_session site paste-yes-2; } || { miss "the pasted lines didn't reach the session"; return 1; }
  snap 37-pasted
}

# Sindri reads usage once a minute, so the row can take that long after serve started.
usage_row() { prove_get /sindri/home | tee "$OUT/home.json" | jq -e --arg t "$OUT_OF_USAGE" 'any((.needsYou + .moving)[]; .kind == "agent-limited" and .title == $t)' > /dev/null 2>&1; }
step_usage() {
  wait_until 90 usage_row || { miss "Sindri never listed the made-up agent that is out of usage (see $OUT/home.json)"; return 1; }
  tap "Usage" && see "$OUT_OF_USAGE" 20000 || return 1
  ! d wait-for --contains "Nobody is out of usage" --wait-ms 200 > /dev/null 2>&1 || { miss "the tab names an agent and says nobody is out"; return 1; }
  [ -z "$(phone_problem)" ] || { miss "the Usage tab shows a problem: $(phone_problem)"; return 1; }
  snap 38-usage
}

# --- the Mate -------------------------------------------------------------------------------------------------------
mate_tmux() { tmux -S "$TMUX_TMPDIR/tmux-$(id -u)/sindri-launch" "$@"; }
mate_starts() { cat "$E2E_SCRATCH/mate.pids" 2> /dev/null | wc -l; }
mate_pid() { tail -n 1 "$E2E_SCRATCH/mate.pids" 2> /dev/null; }
started_times() { [ "$(mate_starts)" = "$1" ]; }
pid_gone() { ! kill -0 "$1" 2> /dev/null; }
# After each start: its tmux server goes on the list of what the walk must stop.
mate_record() {
  local pid
  pid="$(mate_tmux display-message -p '#{pid}' 2> /dev/null)" && [ -n "$pid" ] || { miss "the Mate doesn't run in the walk's own tmux"; return 1; }
  [ "$pid" = "$MATE_TMUX_PID" ] || { MATE_TMUX_PID="$pid"; e2e_record "$pid" "tmux server of the Mate"; }
}
has_mate_tab() { d search --type Button --limit 100 2> /dev/null | jq -e 'any(.matches[]; .visible and ((.text // "") == "Mate" or ((.name // "") | startswith("Mate"))))' > /dev/null; }

# 0: a phone may ask this Sindri about its Mate. 1: this Sindri keeps that route closed to phones.
mate_route_open() {
  tap "Mate" || return 0
  ! d wait-for --contains "route isn't open to a paired device" --wait-ms 5000 > /dev/null 2>&1
}

step_mate_start() {
  tap "Mate" && see "The Mate isn't running." 20000 && snap 40-mate-stopped && tap "Start the Mate" && see "Start the Mate?" || return 1
  snap 41-mate-asks
  tap "Not now" && sleep 2 || return 1
  started_times 0 || { miss "the Mate started without a yes"; return 1; }
  tap "Start the Mate" && see "Start the Mate?" && tap "Start" || return 1
  wait_until 30 started_times 1 || { miss "a yes to 'Start the Mate?' started $(mate_starts) Mates"; return 1; }
  mate_record && terminal_follows mate 30 && snap 42-mate-runs
}
step_mate_restart() {
  local old
  old="$(mate_pid)"
  { [ -n "$old" ] && ! pid_gone "$old"; } || { miss "no Mate runs before the restart"; return 1; }
  tap "Mate" && tap "Restart" && see "Restart the Mate?" && snap 43-mate-restart-asks && tap "Keep it" && sleep 2 || return 1
  { started_times 1 && ! pid_gone "$old"; } || { miss "the Mate was replaced without a yes"; return 1; }
  tap "Restart" && see "Restart the Mate?" && tap "Restart" || return 1
  wait_until 30 started_times 2 || { miss "a yes to 'Restart the Mate?' started $(($(mate_starts) - 1)) new Mates"; return 1; }
  wait_until 10 pid_gone "$old" || { miss "the old Mate still runs beside the new one"; return 1; }
  mate_record && terminal_follows mate 30 && snap 44-mate-restarted
}
# The Mate's own process ends, as when it is told to exit. Its tmux session can outlive it.
step_mate_ends() {
  local old
  old="$(mate_pid)"
  { [ -n "$old" ] && ! pid_gone "$old"; } || { miss "no Mate runs that could end"; return 1; }
  tap "Mate" && wait_until 30 pane_live || { miss "no live Mate on the screen before it ends"; return 1; }
  : > "$E2E_SCRATCH/mate.quit"
  wait_until 10 pid_gone "$old"
  rm -f -- "$E2E_SCRATCH/mate.quit"
  if see "The Mate isn't running." 30000 && see "Start the Mate" 2000; then snap 45-mate-ended; return 0; fi
  snap 45-mate-ended
  miss "30 s after the Mate ended the tab doesn't offer Start; Sindri says '$(prove_get /sindri/mate | jq -r '.state // empty')', the tab shows: $(d search --type TextBlock --limit 100 2> /dev/null | jq -r '[.matches[] | select(.visible and (.text // "") != "") | .text] | unique | join(" | ")' | cut -c1-300)"
  return 1
}
# The phone still shows "Start" while somebody at the computer has started the Mate: a yes must leave that one alone.
step_mate_start_running() {
  local pid starts
  mate_tmux kill-session -t snd-mate > /dev/null 2>&1
  tap "Needs You" && tap "Mate" && see "The Mate isn't running." 20000 && tap "Start the Mate" && see "Start the Mate?" || return 1
  cli mate restart > "$OUT/mate-restart.log" 2>&1 || { miss "sindri mate restart failed (see $OUT/mate-restart.log)"; return 1; }
  pid="$(mate_pid)" starts="$(mate_starts)"
  mate_record || return 1
  if d click --type Button --text "Start" > /dev/null 2>&1; then
    sleep 5
  else
    echo "S27: the tab saw the new Mate before the tap, so the yes could not be given" | tee -a "$E2E_RESULTS"
  fi
  { started_times "$starts" && ! pid_gone "$pid"; } || { miss "Start on the phone replaced the Mate that already ran"; return 1; }
  terminal_follows mate 30 && snap 46-mate-left-alone
}
mate_done() { mate_tmux kill-session -t snd-mate > /dev/null 2>&1; }

# --- a second computer -------------------------------------------------------------------------------------------
# connected <name> [<ms>]: the tabs of that computer are on the screen (its pill), not the Connecting screen.
connected() { d wait-for --name "$1, computers" --wait-ms "${2:-30000}" > /dev/null 2>&1; }
# The row of a computer in the list: a button whose spoken name begins with the computer's name.
tap_row() {
  local id
  id="$(d search --type Button 2> /dev/null | jq -r --arg n "$1," '[.matches[] | select(.visible and ((.name // "") | startswith($n)))][0].id // empty')"
  if [ -z "$id" ] || ! d click --node-id "$id" > /dev/null 2>&1; then miss "no row for '$1' in the computer list"; fi
}
to_computers() { tap "$1, computers" && see "Add computer"; }

step_second_add() {
  local line want shown
  to_computers studio && snap 20-computers-first-connected && tap "Add computer" && see "The computer's password" || return 1
  fill Name laptop && fill Host 127.0.0.1 && fill User "$PHONE_USER" && fill Port "$(cat "$BOX2/ssh-port")" &&
    fill "The computer's password" not-a-real-password && snap 21-second-add && tap "Add computer" || return 1
  see "It matches: trust this computer" && snap 22-second-fingerprint || return 1
  want="$(ssh-keygen -lf "$BOX2/sshd/host_key.pub" | awk '{ print $2 }' | cut -d: -f2)"
  shown="$(d search --contains "SHA256:" 2> /dev/null | jq -r '.matches[0].text' | sed 's/^SHA256: //; s/ //g')"
  [ "$shown" = "$want" ] || { miss "the second computer's fingerprint on screen is '$shown', ssh-keygen says '$want'"; return 1; }
  tap "It matches: trust this computer" && see "only takes keys" 30000 && tap "Use a key" && see "Sign in with a key" && snap 23-second-key-line && tap "Copy line" || return 1
  sleep 0.5
  line="$(sed -n 's/^copied //p' "$PHONE_HOST_LOG" | tail -n 1)"
  printf '%s\n' "$line" >> "$BOX2/home/.ssh/authorized_keys"
  tap "Connect" && see "Checking Sindri" 20000 && snap 24-second-connecting || return 1
  connected laptop 45000 || { snap 25-second-after-45s; miss "45 s after Connect the screen still shows no tabs for 'laptop'"; return 1; }
  snap 25-second-connected
  [ "$(on_second cli remote status --json | jq '[.devices[] | select(.name == "e2e-phone" and .revokedAt == null)] | length')" = 1 ] ||
    { miss "the second Sindri lists no paired e2e-phone"; return 1; }
}

# What the second computer's tabs and the list show: its own question, none of the first computer's.
step_second_screens() {
  local spec='{"slug":"laptop-ask","spec":{"version":1,"name":"Laptop ask","nodes":[{"id":"start","type":"manual","config":{}},{"id":"ask","type":"ask_owner","config":{"question":"Which branch should the laptop build?"}}],"edges":[{"from":"start","to":"ask"}]}}'
  AW_SINDRI_HOME="$HOME2" prove_post /sindri/workflows "$spec" > "$OUT/wf-laptop.json"
  on_second cli wf activate laptop-ask > "$OUT/wf-laptop-run.log" 2>&1
  on_second cli wf run laptop-ask --json >> "$OUT/wf-laptop-run.log" 2>&1
  local began
  tap "Needs You" || return 1
  began="$(now_ms)"
  if ! see "Which branch should the laptop build?" 30000; then
    snap 26-second-after-30s
    # Still a failure. These two lines say which side is late: the computer's own list, or the phone's read of it.
    echo "after 30 s the second computer lists $(AW_SINDRI_HOME="$HOME2" prove_get /sindri/needs-you | jq '.rows | length') rows waiting" | tee -a "$E2E_RESULTS"
    if d wait-for --contains "Which branch should the laptop build?" --wait-ms 120000 > /dev/null 2>&1; then
      echo "the phone showed the question $(($(now_ms) - began)) ms after its tab opened" | tee -a "$E2E_RESULTS"
    else
      echo "the phone still didn't show the question $(($(now_ms) - began)) ms after its tab opened" | tee -a "$E2E_RESULTS"
    fi
    return 1
  fi
  snap 26-second-needs-you || return 1
  if d search --contains "$Q_NOTE" 2> /dev/null | jq -e '[.matches[] | select(.visible)] | length > 0' > /dev/null; then
    miss "the first computer's question shows on the second computer's tab"
    return 1
  fi
  tap "Wall" && see "No sessions running" 20000 && snap 27-second-wall || return 1
  tap "Boards" && see "No board yet" 20000 && snap 27-second-boards || return 1
  to_computers laptop && snap 28-computers-second-connected
}

# Switch back and forth. The waits of the two commands are off: the connect is as fast as it gets.
step_switch() {
  local n="${PHONE_E2E_SWITCHES:-10}" i name stuck=0 began ms times=""
  rm -f -- "${BOX:?}/slow" "${BOX2:?}/slow"
  for i in $(seq 1 "$n"); do
    if [ $((i % 2)) = 1 ]; then name=studio; else name=laptop; fi
    # An earlier step that failed can leave either computer's tabs on the screen.
    if connected studio 200; then to_computers studio || return 1; elif connected laptop 200; then to_computers laptop || return 1; fi
    began="$(now_ms)"
    tap_row "$name" || return 1
    if connected "$name" 30000; then
      ms=$(($(now_ms) - began))
      times="$times $ms"
    else
      stuck=$((stuck + 1))
      snap "29-switch-$i-stuck"
      echo "switch $i to $name: no tabs after 30 s (see 29-switch-$i-stuck.png)" | tee -a "$E2E_RESULTS"
      tap "Cancel" > /dev/null 2>&1 || true
      see "Add computer" 5000 > /dev/null 2>&1 || true
      continue
    fi
    [ "$i" = 1 ] && snap 29-switched-back
  done
  echo "switches: $n, stuck: $stuck, ms to tabs:$times (load $(load))" | tee -a "$E2E_RESULTS"
  [ "$stuck" = 0 ] || { miss "$stuck of $n switches never showed the tabs"; return 1; }
  # The cut and the revoke below are about the first computer.
  if ! connected studio 1000; then
    to_computers laptop && tap_row studio || return 1
    connected studio || { miss "can't get back to 'studio'"; return 1; }
  fi
  tap "Needs You"
}

# The driver answered and shows no banner. A search that failed prints no match list, so it is not "gone".
banner_gone() { d search --contains "Reconnecting to" 2> /dev/null | jq -es 'length == 1 and ([.[0].matches[] | select(.visible)] | length == 0)' > /dev/null 2>&1; }
# cut_and_return <picture number>: the ssh server and its connections are killed, then started again.
cut_and_return() {
  local began
  sshd_stop "$SSHD_PID"
  SSHD_PID=""
  see "Reconnecting to studio" 45000 && snap "$1-reconnecting" || return 1
  sshd_start "$BOX" || { miss "sshd didn't start again"; return 1; }
  SSHD_PID="$STARTED"
  began="$(now_ms)"
  wait_until 60 banner_gone || { miss "still reconnecting 60 s after the computer came back"; return 1; }
  # The banner also goes when the app gives up, so the tabs of 'studio' must be back.
  connected studio 5000 || { miss "the reconnecting banner went, but the screen shows no tabs for 'studio'"; return 1; }
  echo "reconnected after $(($(now_ms) - began)) ms (load $(load))" | tee -a "$E2E_RESULTS"
}
step_cut() { tap "Needs You" && cut_and_return 14 && snap 15-back; }
step_cut_wall() {
  tap "Wall" && see "Codex" 20000 && tap "Codex" || return 1
  wait_until 30 pane_live || { miss "no live terminal before the cut"; return 1; }
  cut_and_return 30 && terminal_follows site 30 && snap 30-wall-back
}

# The stubs of the agent CLIs and gh: only serve's own model-list probes may have reached them.
step_no_outside_calls() {
  local calls
  calls="$(e2e_cli_calls_ok)" || { miss "$(tr '\n' ';' <<< "$calls")"; return 1; }
}

# Sindri's half: the revoke ends what the phone has open.
# The walk revokes right after the cut test, so the phone's event stream is only seconds old. PHONE_E2E_SETTLE=<seconds> lets it age first.
step_revoke_server() {
  sleep "${PHONE_E2E_SETTLE:-0}"
  REVOKED_AT="$(now_ms)"
  cli remote revoke "$DEVICE" > "$OUT/revoke.log" 2>&1 || { miss "sindri remote revoke failed (see $OUT/revoke.log)"; return 1; }
  grep -q '[1-9][0-9]* open connection(s) ended' "$OUT/revoke.log" || { miss "the revoke ended no open connection (see $OUT/revoke.log)"; return 1; }
}

# The phone's half: the session ends on the screen at once, not at the link's next probe.
step_revoke_screen() {
  if see "This phone's access ended" 3000; then
    echo "access ended on screen $(($(now_ms) - REVOKED_AT)) ms after the revoke started (load $(load))" | tee -a "$E2E_RESULTS"
    snap 17-access-ended
    return 0
  fi
  snap 16-after-revoke
  if see "This phone's access ended" 60000; then miss "the screen said so only after $(($(now_ms) - REVOKED_AT)) ms (load $(load))"; else miss "no 'access ended' screen 60 s after the revoke"; fi
  snap 17-access-ended
  return 1
}

DEVICE=""
REVOKED_AT=0
check S1 "unlock and empty list" step_unlock
check S2 "add a computer" step_add
check S3 "check the fingerprint" step_fingerprint
e2e_skip S4 "sign in with the password" "a user-level sshd can't check a password, and the walk uses no real one"
check S5 "a key-only computer" step_keys_only
check S6 "sign in with the phone's key" step_sign_in
check S7 "pair" step_pair
check S8 "Boards" step_boards
check S9 "answer a question in Needs You" step_needs_you
check S10 "answer a question that has choices" step_needs_you_choice
check S18 "a half-typed answer keeps its text and focus when a second question arrives" step_typing_survives_event
check S21 "the open Duo: list and picked item side by side, a half-typed answer stays" step_duo
check S28 "open a card and move it" step_card
check S11 "open two sessions' terminals, live" step_wall
check S22 "several lines ask before they go to the terminal" step_paste
check S23 "Usage names the agent that is out of usage" step_usage
mate_missing=""
if ! has_mate_tab; then mate_missing="this phone app has no Mate tab"; elif ! mate_route_open; then mate_missing="this sindri doesn't let a phone reach the Mate"; fi
if [ -z "$mate_missing" ]; then
  check S24 "the Mate: Start asks first, then its terminal shows" step_mate_start
  check S25 "the Mate: Restart asks first, then the new one shows" step_mate_restart
  check S26 "the Mate ends: the tab says so and offers Start" step_mate_ends
  check S27 "the Mate: Start leaves one that already runs alone" step_mate_start_running
  mate_done
else
  for id in S24 S25 S26 S27; do e2e_skip "$id" "the Mate tab" "not run: $mate_missing"; done
fi
check S15 "add a second computer while connected to the first" step_second_add
check S16 "the second computer's screens show only its own things" step_second_screens
check S17 "switch between the two computers" step_switch
check S19 "cut the connection with a terminal open: it comes back live" step_cut_wall
check S12 "cut the connection and come back" step_cut
check S13 "revoke the phone: Sindri ends its connections" step_revoke_server
check S14 "revoke the phone: its screen ends the session at once" step_revoke_screen
check S20 "no agent CLI and no gh was called" step_no_outside_calls

cli remote status --json > "$OUT/status-end.json" 2>&1
cli stop > /dev/null 2>&1
on_second cli stop > /dev/null 2>&1
SECOND_UP=""
echo "screenshots and logs: $OUT"
e2e_finish
