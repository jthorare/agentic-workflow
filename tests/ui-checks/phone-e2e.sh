#!/usr/bin/env bash
# tests/ui-checks/phone-e2e.sh — the phone app end to end, as far as Linux can take it. The real phone screens (phone-host: the
# iPhone head's composition with stand-ins for Keychain, Secure Enclave and Face ID) run in a 390 x 844 window on Xvfb and talk
# to a real `sindri serve` through a scratch sshd of this run's own, on loopback, as this user. It never touches ~/.ssh, the
# system ssh service, a real password, the real HOME's Sindri or anyone's tmux.
#
#   Walk: unlock, add a computer, check the fingerprint, sign in with the phone's key, pair, Boards, answer in Needs You,
#   open a session's terminal, add a second computer while connected to the first and switch between them, cut the connection
#   and come back, revoke the phone on the computer. One screenshot a step.
#
#   The screenshots carry no real name: the computers' sshd runs under bwrap with a passwd file that calls this user "alex",
#   and every host is 127.0.0.1.
#
# Build first (one dotnet job at a time):
#   dotnet build tests/ui-checks/phone-host; dotnet build src/Sindri/Aw.Sindri.Host; dotnet build src/UiDriver/Aw.UiDriver.Cli
# Usage: bash tests/ui-checks/phone-e2e.sh        Env: CTXUX_OUT (screenshots and logs), BOARD_E2E_KEEP_HOME=1,
#        PHONE_E2E_SWITCHES (how often to switch between the two computers, default 10). Needs bwrap.
# Exit:  0 every step passed or is not possible here; 1 a step failed; 2 setup broke. Linux only.
set -uo pipefail
# shellcheck source=e2e-lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/e2e-lib.sh"

SINDRI_BIN="${SINDRI_BIN:-$CTX_ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri}"
PHONE_DLL="${PHONE_DLL:-$CTX_ROOT/artifacts/bin/PhoneHost.Testing/debug/aw-phone-host.dll}"
DRIVER="${AW_UI_DRIVER_BIN:-$CTX_ROOT/artifacts/bin/Aw.UiDriver.Cli/debug/aw-ui-driver}"
SSHD=""
for p in /usr/sbin/sshd /snap/core24/current/usr/sbin/sshd; do [ -x "$p" ] && SSHD="$p" && break; done
REAL_HOME="$HOME"
DOTNET_DIR="${DOTNET_ROOT:-$HOME/.dotnet}"

e2e_init phone-e2e
for f in "$SINDRI_BIN" "$PHONE_DLL" "$DRIVER" "$SSHD"; do [ -n "$f" ] && [ -e "$f" ] || setup_fail "missing: ${f:-an sshd program} (build first)"; done

# Two computers of this run's own: each one's HOME, Sindri home, state folder and tmux sockets are inside the scratch folder.
PHONE_USER=alex
command -v bwrap > /dev/null 2>&1 || setup_fail "bwrap is needed (the sample user name)"
{
  getent passwd | awk -F: -v u="$(id -u)" '$3 != u && $1 != "'"$PHONE_USER"'"'
  echo "$PHONE_USER:x:$(id -u):$(id -g)::/nonexistent:/bin/sh"
} > "$E2E_SCRATCH/passwd"
free_port() { python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1",0)); print(s.getsockname()[1])'; }
export DOTNET_ROOT="$DOTNET_DIR" SINDRI="$SINDRI_BIN"
unset TMUX

# make_computer <dir> <sindri home>: folders, the `sindri` that ssh runs, and the sshd's config. Sets nothing in this shell.
make_computer() {
  local box="$1" sindri_home="$2" port remote ssh_port
  mkdir -p "$box/home/.ssh" "$box/state" "$box/tmux" "$box/ssh-stubs" "$box/sshd" "$sindri_home" || return 1
  chmod 700 "$box/tmux"
  ln -s "${AW_STATE_DIR_REAL:?}/cache" "$box/state/cache"
  port="$(free_port)" remote="$(free_port)" ssh_port="$(free_port)"
  echo "$ssh_port" > "$box/ssh-port"
  cat > "$box/env" <<ENV
export HOME='$box/home' AW_SINDRI_HOME='$sindri_home' AW_STATE_DIR='$box/state' TMUX_TMPDIR='$box/tmux'
export AW_SINDRI_PORT='$port' AW_SINDRI_REMOTE_PORT='$remote'
ENV
  # While the file `slow` exists the two commands wait, only to hold the Connecting screen long enough to photograph it.
  cat > "$box/ssh-stubs/sindri" <<STUB
#!/bin/sh
. '$box/env'
export DOTNET_ROOT='$DOTNET_ROOT'
if [ -e '$box/slow' ]; then
  case "\$*" in "remote status --json") sleep 3 ;; "remote pair --json") : > '$box/pairing'; sleep 4 ;; esac
fi
exec '$SINDRI_BIN' "\$@"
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
ForceCommand /usr/bin/env -i SSH_CONNECTION="\$SSH_CONNECTION" HOME=$box/home PATH=$box/ssh-stubs:/usr/bin:/bin /bin/sh -c "\$SSH_ORIGINAL_COMMAND"
CONF
}

AW_STATE_DIR_REAL="${AW_STATE_DIR:-$REAL_HOME/.agentic-workflow}"
BOX="$E2E_SCRATCH/box"
BOX2="$E2E_SCRATCH/box2"
HOME2="$E2E_SCRATCH/sindri2"
make_computer "$BOX" "$AW_SINDRI_HOME" || setup_fail "no first scratch computer"
make_computer "$BOX2" "$HOME2" || setup_fail "no second scratch computer"
# This shell is the person at the first computer.
# shellcheck disable=SC1091
. "$BOX/env"
SSH_PORT="$(cat "$BOX/ssh-port")"

cli() { timeout 60 "$SINDRI_BIN" "$@"; }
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
phone_cleanup() {
  sshd_stop "$SSHD_PID"
  sshd_stop "$SSHD2_PID"
  if [ -n "$SECOND_UP" ]; then on_second cli stop > /dev/null 2>&1 || true; fi
}

listening() { [ "$(cli remote status --json 2> /dev/null | jq -r '.listening')" = true ]; }
now_ms() { date +%s%3N; }

unset DISPLAY
# Wider than the window, so the pointer (the screen's middle) is not over the phone and no button photographs as hovered.
xvfb_start 1400x1000x24 || setup_fail "no Xvfb display came up"
# The server first, then the lib's cleanup with the exit code the script had.
# shellcheck disable=SC2154
trap 'rc=$?; phone_cleanup; (exit "$rc"); e2e_cleanup' EXIT
e2e_record "$XVFB_PID" "Xvfb"

# A computer in use has a profile; the boards can't be read without one.
cli profile init > "$OUT/profile.log" 2>&1 || setup_fail "sindri profile init (see $OUT/profile.log)"
setsid "$SINDRI_BIN" serve > "$OUT/serve.log" 2>&1 &
e2e_record "$!" "sindri serve"
wait_until 90 listening || setup_fail "the remote port never opened (see $OUT/serve.log)"
e2e_record_serve
on_second cli profile init > "$OUT/profile2.log" 2>&1 || setup_fail "sindri profile init on the second computer"
# shellcheck disable=SC1091
(. "$BOX2/env" && exec setsid "$SINDRI_BIN" serve) > "$OUT/serve2.log" 2>&1 &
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
setsid "$DOTNET_DIR/dotnet" "$PHONE_DLL" > "$OUT/app.log" 2>&1 &
APP_WRAPPER_PID=$!
e2e_record "$APP_WRAPPER_PID" "phone app"
"$DRIVER" ready --wait-ms 60000 > /dev/null 2>&1 || setup_fail "the phone app's driver never answered (see $OUT/app.log)"

# --- the phone's screen -------------------------------------------------------------------------------------------
see() { d wait-for --contains "$1" --wait-ms "${2:-15000}" > /dev/null 2>&1 || miss "no '$1' on the screen"; }
tap() { sleep 0.3; d click --type Button --text "$1" > /dev/null 2>&1 || d click --type Button --name "$1" > /dev/null 2>&1 || d click --text "$1" > /dev/null 2>&1 || miss "can't tap '$1'"; }
fill() { d type --name "$1" --value "$2" --replace > /dev/null 2>&1 || miss "no field '$1'"; }
snap() { sleep 0.6; shot "$1"; }
skip() { printf 'NOT POSSIBLE %s %s: %s\n' "$1" "$2" "$3" | tee -a "$E2E_RESULTS"; }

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

seed_question() {
  local spec='{"slug":"phone-ask","spec":{"version":1,"name":"Phone ask","nodes":[{"id":"start","type":"manual","config":{}},{"id":"ask","type":"ask_owner","config":{"question":"Which port should the remote server use?"}}],"edges":[{"from":"start","to":"ask"}]}}'
  local choice='{"slug":"phone-choice","spec":{"version":1,"name":"Phone choice","nodes":[{"id":"start","type":"manual","config":{}},{"id":"ask","type":"ask_owner","config":{"question":"Ship the release?","choices":["yes","no"]}}],"edges":[{"from":"start","to":"ask"}]}}'
  prove_post /sindri/workflows "$spec" > "$OUT/wf-ask.json"
  prove_post /sindri/workflows "$choice" > "$OUT/wf-choice.json"
  cli wf activate phone-ask > "$OUT/wf-run.log" 2>&1
  cli wf activate phone-choice >> "$OUT/wf-run.log" 2>&1
  cli wf run phone-ask --json >> "$OUT/wf-run.log" 2>&1
  cli wf run phone-choice --json >> "$OUT/wf-run.log" 2>&1
}

needs_you() { prove_get /sindri/needs-you; }
two_waiting() { [ "$(needs_you | jq '[.rows[] | select(.id | startswith("question:"))] | length')" = 2 ]; }
one_answered() { [ "$(needs_you | jq '[.rows[] | select(.id | startswith("question:"))] | length')" = 1 ]; }

step_needs_you() {
  seed_question
  wait_until 60 two_waiting || { miss "the two workflow questions never reached GET /sindri/needs-you (see $OUT/wf-run.log)"; return 1; }
  needs_you > "$OUT/needs-you.json"
  tap "Needs You" && see "Send answer" 20000 && snap 11-needs-you || return 1
  d type --type TextBox --value "Use 7411" --replace > /dev/null 2>&1 || { miss "can't type in the answer box"; return 1; }
  snap 12-needs-you-typed
  tap "Send answer" || return 1
  wait_until 30 one_answered || { miss "the answer never reached Sindri"; return 1; }
  snap 13-needs-you-answered
  grep -q '^owner-check' <(tail -n 3 "$PHONE_HOST_LOG") || { miss "a yes-capable answer didn't ask for the owner"; return 1; }
}

step_needs_you_choice() {
  see "Ship the release?" 5000 || return 1
  d search --text yes 2> /dev/null | jq -e '.total > 0' > /dev/null ||
    { miss "the question with choices 'yes' / 'no' shows no button to pick one"; return 1; }
}

# Half an answer, then an event on that computer. The last part is typed without naming a box, so it only lands if the box kept the focus.
step_typing_survives_event() {
  local spec='{"slug":"phone-second","spec":{"version":1,"name":"Phone second","nodes":[{"id":"start","type":"manual","config":{}},{"id":"ask","type":"ask_owner","config":{"question":"Which day do we ship?"}}],"edges":[{"from":"start","to":"ask"}]}}'
  d type --type TextBox --value "Half an ans" --replace > /dev/null 2>&1 || { miss "can't type in the answer box"; return 1; }
  prove_post /sindri/workflows "$spec" > "$OUT/wf-second.json"
  cli wf activate phone-second >> "$OUT/wf-run.log" 2>&1
  cli wf run phone-second --json >> "$OUT/wf-run.log" 2>&1
  see "Which day do we ship?" 30000 || return 1
  d type --value "wer" > /dev/null 2>&1 || { snap 19-focus-lost; miss "after the second question arrived the answer box no longer has the focus"; return 1; }
  snap 19-typed-across-event
  d search --type TextBox --contains "Half an answer" 2> /dev/null | jq -e '.total > 0' > /dev/null || { miss "the answer box doesn't hold 'Half an answer' after the second question arrived"; return 1; }
}

# --- a second computer -------------------------------------------------------------------------------------------
# connected <name> [<ms>]: the tabs of that computer are on the screen (its pill), not the Connecting screen.
connected() { d wait-for --name "$1, computers" --wait-ms "${2:-30000}" > /dev/null 2>&1; }
# The row of a computer in the list: a button whose spoken name begins with the computer's name.
tap_row() {
  local id
  id="$(d search --type Button 2> /dev/null | jq -r --arg n "$1," '[.matches[] | select(.visible and ((.name // "") | startswith($n)))][0].id // empty')"
  [ -n "$id" ] && d click --node-id "$id" > /dev/null 2>&1 || miss "no row for '$1' in the computer list"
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
  if d search --contains "Ship the release?" 2> /dev/null | jq -e '[.matches[] | select(.visible)] | length > 0' > /dev/null; then
    miss "the first computer's question shows on the second computer's tab"
    return 1
  fi
  tap "Boards" && sleep 2 && snap 27-second-boards || return 1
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
  echo "switches: $n, stuck: $stuck, ms to tabs:$times" | tee -a "$E2E_RESULTS"
  [ "$stuck" = 0 ] || { miss "$stuck of $n switches never showed the tabs"; return 1; }
  # The cut and the revoke below are about the first computer.
  if ! connected studio 1000; then to_computers laptop && tap_row studio && connected studio || { miss "can't get back to 'studio'"; return 1; }; fi
  tap "Needs You"
}

banner_gone() { ! d search --contains "Reconnecting to" 2> /dev/null | jq -e '[.matches[] | select(.visible)] | length > 0' > /dev/null; }
step_cut() {
  local began
  sshd_stop "$SSHD_PID"
  SSHD_PID=""
  see "Reconnecting to studio" 45000 && snap 14-reconnecting || return 1
  sshd_start "$BOX" || { miss "sshd didn't start again"; return 1; }
  SSHD_PID="$STARTED"
  began="$(now_ms)"
  wait_until 60 banner_gone || { miss "still reconnecting 60 s after the computer came back"; return 1; }
  echo "reconnected after $(($(now_ms) - began)) ms" | tee -a "$E2E_RESULTS"
  snap 15-back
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
    echo "access ended on screen $(($(now_ms) - REVOKED_AT)) ms after the revoke started" | tee -a "$E2E_RESULTS"
    snap 17-access-ended
    return 0
  fi
  snap 16-after-revoke
  if see "This phone's access ended" 60000; then miss "the screen said so only after $(($(now_ms) - REVOKED_AT)) ms"; else miss "no 'access ended' screen 60 s after the revoke"; fi
  snap 17-access-ended
  return 1
}

DEVICE=""
REVOKED_AT=0
check S1 "unlock and empty list" step_unlock
check S2 "add a computer" step_add
check S3 "check the fingerprint" step_fingerprint
skip S4 "sign in with the password" "a user-level sshd can't check a password, and the walk uses no real one"
check S5 "a key-only computer" step_keys_only
check S6 "sign in with the phone's key" step_sign_in
check S7 "pair" step_pair
check S8 "Boards" step_boards
check S9 "answer a question in Needs You" step_needs_you
check S10 "answer a question that has choices" step_needs_you_choice
check S18 "a half-typed answer keeps its text and focus when a second question arrives" step_typing_survives_event
if d search --text "Live Wall" 2> /dev/null | jq -e '.total > 0' > /dev/null; then
  check S11 "open a session's terminal" false
else
  snap 18-tabs-no-terminal
  skip S11 "open a session's terminal" "not testable until team5/phone-terminal and team5/phone-wall are merged into the app"
fi
check S15 "add a second computer while connected to the first" step_second_add
check S16 "the second computer's screens show only its own things" step_second_screens
check S17 "switch between the two computers" step_switch
check S12 "cut the connection and come back" step_cut
check S13 "revoke the phone: Sindri ends its connections" step_revoke_server
check S14 "revoke the phone: its screen ends the session at once" step_revoke_screen

cli remote status --json > "$OUT/status-end.json" 2>&1
cli stop > /dev/null 2>&1
on_second cli stop > /dev/null 2>&1
SECOND_UP=""
echo "screenshots and logs: $OUT"
e2e_finish
