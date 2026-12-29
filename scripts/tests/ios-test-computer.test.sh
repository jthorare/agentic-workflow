#!/usr/bin/env bash
# scripts/ios-test-computer.sh with a stub sindri, sshd and ssh in a temp HOME: the owner's home is refused, stop ends only its
# own processes, two starts make one computer, ssh is loopback only, and no model program or owner token reaches it.
# No real Sindri, sshd, tmux, jq or ~/.ssh is used, and Homebrew is not on the PATH. Needs python3 and perl. Run: bash scripts/tests/ios-test-computer.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SCRIPT="$ROOT/scripts/ios-test-computer.sh"
PASS=0; FAIL=0
ok() { if [ "$2" = "$3" ]; then PASS=$((PASS + 1)); echo "  ok   $1"; else FAIL=$((FAIL + 1)); echo "  FAIL $1: expected $2, got $3"; fi; }
has() { case "$3" in *"$2"*) ok "$1" yes yes ;; *) ok "$1" "text with '$2'" "$3" ;; esac; }

# Short, because the tmux socket path below it has to stay under 104 characters.
TMP="$(cd "$(mktemp -d /tmp/aw-itc.XXXXXX)" && pwd -P)" || exit 2
BYSTANDERS=""
cleanup() {
  [ ! -d "$TMP/c" ] || run stop > /dev/null 2>&1
  # shellcheck disable=SC2086 # one pid a word
  [ -z "$BYSTANDERS" ] || { kill $BYSTANDERS; wait $BYSTANDERS; } 2> /dev/null
  rm -rf "$TMP"
}
trap cleanup EXIT

mkdir -p "$TMP/owner/.agentic-workflow/sindri-app" "$TMP/owner/.ssh" "$TMP/stubs" "$TMP/owner-bin"
echo "the owner's" > "$TMP/owner/.agentic-workflow/sindri-app/keep"
# Model programs of the owner, on the caller's PATH.
for p in claude codex ollama gemini; do printf '#!/bin/sh\necho OWNER\n' > "$TMP/owner-bin/$p"; chmod +x "$TMP/owner-bin/$p"; done

cat > "$TMP/stubs/sindri" <<'STUB'
#!/bin/bash
here="$(dirname "$0")"
case "$1 ${2:-}" in
  "serve "*)
    echo started >> "$here/serves"
    env > "$AW_SINDRI_HOME/env.txt"
    for sh in /bin/bash /bin/zsh; do
      [ -x "$sh" ] || continue
      for p in claude codex cursor-agent agy gemini ollama; do "$sh" -lc "command -v $p" 2> /dev/null; done
    done > "$AW_SINDRI_HOME/programs.txt"
    for p in security open osascript ssh gh caffeinate terminal-notifier rex; do
      echo "$p $(/bin/bash -lc "command -v $p" 2> /dev/null)"
    done > "$AW_SINDRI_HOME/refusing.txt"
    # Reparented at once, so that only its record ends it.
    temporal="$(sh -c 'exec sleep 300 > /dev/null 2>&1 & echo $!')"
    echo "$temporal" > "$here/temporal"
    # A program a session left running: it names the folder nowhere but in its working directory.
    [ ! -e "$here/detach" ] || (cd "$HOME/work" && exec sh -c 'exec nohup sleep 300 > /dev/null 2>&1 & echo $!') > "$here/detached"
    printf '{"pid":%s,"temporal":{"pid":%s},"token":"t"}\n' "$$" "$temporal" > "$AW_SINDRI_HOME/control.json"
    exec sleep 300 ;;
  "stop "*) pid="$(sed -n 's/^{"pid":\([0-9]*\).*/\1/p' "$AW_SINDRI_HOME/control.json" 2> /dev/null)"; [ -z "$pid" ] || kill "$pid" 2> /dev/null; rm -f "$AW_SINDRI_HOME/control.json" ;;
  "remote status")
    pid="$(sed -n 's/^{"pid":\([0-9]*\).*/\1/p' "$AW_SINDRI_HOME/control.json" 2> /dev/null)"
    [ -n "$pid" ] && kill -0 "$pid" 2> /dev/null && { echo '{"listening":true}'; exit 0; }
    echo '{"listening":false}'; exit 1 ;;
  "profile init")
    # As Sindri: it refuses when a profile exists.
    [ ! -e "$AW_SINDRI_HOME/profile/profile.yaml" ] || { echo "SND-PROFILE-002 a profile already exists" >&2; exit 2; }
    mkdir -p "$AW_SINDRI_HOME/profile" && : > "$AW_SINDRI_HOME/profile/profile.yaml"
    # Holds a start in the middle while the file `slow` is there and the suite, whose pid it holds, is alive.
    [ ! -e "$here/slow" ] || { : > "$here/inside"; while [ -e "$here/slow" ] && kill -0 "$(cat "$here/slow")" 2> /dev/null; do sleep 0.2; done; } ;;
  *) : ;;
esac
STUB
cat > "$TMP/stubs/sshd" <<'STUB'
#!/bin/bash
# Listens where the config says; the file `listen` next to it names another address, the file `refuse` makes it fail.
here="$(dirname "$0")"
[ ! -e "$here/refuse" ] || { echo "stub: refused" >&2; exit 255; }
while [ $# -gt 0 ]; do [ "$1" = -f ] && config="$2"; shift; done
port="$(awk '$1 == "Port" { print $2 }' "$config")"
addr="$(awk '$1 == "ListenAddress" { print $2 }' "$config")"
[ ! -e "$here/listen" ] || addr="$(cat "$here/listen")"
exec python3 -c 'import socket,sys,time
s=socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind((sys.argv[1], int(sys.argv[2]))); s.listen(64); time.sleep(300)' "$addr" "$port"
STUB
# The "connection": run the config's ForceCommand the way sshd does.
cat > "$TMP/stubs/ssh" <<'STUB'
#!/bin/bash
here="$(dirname "$0")"
while [ $# -gt 1 ]; do [ "$1" = -i ] && key="$2"; shift; done
[ ! -e "$here/nologin" ] || exit 255
forced="$(awk '$1 == "ForceCommand" { print $2 }' "$(dirname "$key")/sshd_config")"
[ -n "$forced" ] || { echo "stub: the config has no ForceCommand" >&2; exit 255; }
SSH_ORIGINAL_COMMAND="$1" SSH_CONNECTION="127.0.0.1 1 127.0.0.1 2" exec "$forced"
STUB
chmod +x "$TMP/stubs/"*

free_port() { python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1",0)); print(s.getsockname()[1])'; }
PORT="$(free_port)"; REMOTE="$(free_port)"; SSHPORT="$(free_port)"
# The owner's tmux and jq are stand-ins. The script must never reach the real ones: they are not on this PATH.
printf '#!/bin/sh\necho "$@" >> "$(dirname "$0")/tmux.calls"\n' > "$TMP/owner-bin/tmux"
printf '#!/bin/sh\nexit 1\n' > "$TMP/owner-bin/jq"
chmod 755 "$TMP/owner-bin/tmux" "$TMP/owner-bin/jq"
SAFE_PATH="$TMP/owner-bin:/usr/bin:/bin:/usr/sbin:/sbin"
# Mode, content, write time and change time of files that must stay as they are.
state_of() { python3 -c 'import hashlib,os,sys
for f in sys.argv[1:]:
    s=os.stat(f); print(oct(s.st_mode), s.st_mtime_ns, s.st_ctime_ns, hashlib.md5(open(f,"rb").read()).hexdigest())' "$@"; }

# Every run is the owner's shell with secrets in it. The caller's state folders are not: the script looks in them for the
# Temporal program, and scripts/ci/bash-tests.sh sets AW_STATE_DIR.
run() {
  (cd "$TMP" && env -u AW_STATE_DIR -u AW_SINDRI_HOME HOME="$TMP/owner" PATH="$SAFE_PATH" GH_TOKEN=s1 ANTHROPIC_API_KEY=s2 OPENAI_API_KEY=s3 SSH_AUTH_SOCK=/s4 \
    TZ="${ZONE:-UTC}" AW_FLEET_DIR=/s5 CLAUDECODE=1 LINEAR_API_KEY=s6 AW_TEST_SECRET=s7 \
    IOS_TEST_DIR="${DIR:-$TMP/c}" IOS_TEST_SINDRI="${BUILD:-$TMP/stubs/sindri}" IOS_TEST_SSHD="$TMP/stubs/sshd" IOS_TEST_SSH="$TMP/stubs/ssh" \
    IOS_TEST_PORT="${P:-$PORT}" IOS_TEST_REMOTE_PORT="$REMOTE" IOS_TEST_SSH_PORT="$SSHPORT" bash "${UNDER_TEST:-$SCRIPT}" "$@") 2>&1
}
alive() { kill -0 "$1" 2> /dev/null && echo yes || echo no; }
owner_files() { find "$TMP/owner/.agentic-workflow/sindri-app" "$TMP/owner/.ssh" | sort | tr '\n' ' '; }
BEFORE="$(owner_files)"

echo "Start_refuses_the_owners_home"
H="$TMP/owner/.agentic-workflow/sindri-app"
ln -s "$H" "$TMP/link"
ln -s "$TMP/owner/.agentic-workflow" "$TMP/parent-link"
for d in "$H" "$H/inside" "$TMP/owner/.agentic-workflow" "$TMP/link" "$TMP/link/x" "$TMP/parent-link/sindri-app" \
  "owner/.agentic-workflow/sindri-app" "c/../owner/.agentic-workflow/sindri-app"; do
  out="$(DIR="$d" run start)"; rc=$?
  ok "refused: ${d/#$TMP/T}" 2 "$rc"
done
has "it says why" "owner's" "$(DIR="$TMP/link" run start)"
mkdir -p "$TMP/custom"
out="$(cd "$TMP" && env -u AW_STATE_DIR HOME="$TMP/owner" PATH="$SAFE_PATH" AW_SINDRI_HOME="$TMP/custom" IOS_TEST_DIR="$TMP/custom" bash "$SCRIPT" start 2>&1)"; ok "the caller's AW_SINDRI_HOME is refused too" 2 $?
out="$(DIR="$TMP/stubs" run start)"; ok "a folder it did not make is refused" 2 $?
out="$(DIR="$TMP/stubs" run stop)"; ok "and stop does not remove it" 2 $?
ok "which is still there" yes "$([ -x "$TMP/stubs/sindri" ] && echo yes)"
out="$(P=7410 run start)"; ok "the owner's port is refused" 2 $?
ok "the owner's home and ~/.ssh are unchanged" "$BEFORE" "$(owner_files)"

echo "Two_starts_make_one_computer"
out="$(run start)"; rc=$?
ok "start" 0 "$rc"; [ "$rc" = 0 ] || echo "$out"
pids="$(cut -d'|' -f1 "$TMP/c/pids" 2> /dev/null | tr '\n' ' ')"
out="$(run start)"; ok "a second start exits 0" 0 $?
has "and says so" "already running" "$out"
ok "one serve was started" 1 "$(wc -l < "$TMP/stubs/serves" 2> /dev/null | tr -d ' ')"
ok "the same processes" "$pids" "$(cut -d'|' -f1 "$TMP/c/pids" 2> /dev/null | tr '\n' ' ')"
run status > /dev/null; ok "status is 0 while it runs" 0 $?

echo "Ssh_server_listens_on_loopback_only"
CONF="$TMP/c/ssh/sshd_config"
ok "one ListenAddress, loopback" "127.0.0.1" "$(awk '$1 == "ListenAddress" { print $2 }' "$CONF" 2> /dev/null)"
ok "keys only" "no" "$(awk '$1 == "PasswordAuthentication" { print $2 }' "$CONF" 2> /dev/null)"
ok "a tunnel reaches the test remote port only" "127.0.0.1:$REMOTE" "$(awk '$1 == "PermitOpen" { print $2 }' "$CONF" 2> /dev/null)"
ok "the authorized_keys file is the test computer's own" "$TMP/c/user/.ssh/authorized_keys" "$(awk '$1 == "AuthorizedKeysFile" { print $2 }' "$CONF" 2> /dev/null)"
ok "no terminal" "no" "$(awk '$1 == "PermitTTY" { print $2 }' "$CONF" 2> /dev/null)"
ok "no unix socket forwarding" "no" "$(awk '$1 == "AllowStreamLocalForwarding" { print $2 }' "$CONF" 2> /dev/null)"
if [ -x /usr/sbin/sshd ]; then
  said="$(/usr/sbin/sshd -t -f "$CONF" 2>&1)"; rc=$?
  # Some Linux sshd wants a folder that only root makes.
  case "$said" in *"privilege separation"*) echo "  skip sshd -t: $said" ;; *) ok "this sshd takes the config: $said" 0 "$rc" ;; esac
fi
ok "the check key is not left authorized" 0 "$(wc -c < "$TMP/c/user/.ssh/authorized_keys" 2> /dev/null | tr -d ' ')"

echo "The_temporal_process_is_recorded"
ok "by its own pid" "$(cat "$TMP/stubs/temporal" 2> /dev/null)" "$(awk -F'|' '$3 == "temporal" { print $1 }' "$TMP/c/pids" 2> /dev/null)"

echo "Only_stand_in_agents_can_start"
ENVF="$TMP/c/s/env.txt"
ok "no program outside the test folder" "" "$(grep -v "^$TMP/c/bin/" "$TMP/c/s/programs.txt" 2> /dev/null)"
ok "claude and codex are the stand-ins, also in a login shell" yes "$(grep -qx "$TMP/c/bin/claude" "$TMP/c/s/programs.txt" && grep -qx "$TMP/c/bin/codex" "$TMP/c/s/programs.txt" && echo yes)"
ok "every refusing stub is found in the test folder" "" "$(awk -v d="$TMP/c/bin/" '$2 != d $1 { print $1 }' "$TMP/c/s/refusing.txt" 2> /dev/null | tr '\n' ' ')"
ok "all eight" 8 "$(wc -l < "$TMP/c/s/refusing.txt" 2> /dev/null | tr -d ' ')"
ok "PATH is the test bin and the system's" "$TMP/c/bin:/usr/bin:/bin:/usr/sbin:/sbin" "$(sed -n 's/^PATH=//p' "$ENVF" 2> /dev/null)"

has "a terminal with the stand-in claude is asked for" "-L stand-in new-session -d -s stand-in" "$(cat "$TMP/owner-bin/tmux.calls" 2> /dev/null)"

echo "The_stand_in_claude_writes_what_it_is_told_into_its_transcript"
# The stand-in as the Mate runs it: in a terminal, with the Mate's arguments and no TMPDIR. The hook's jq keeps what it is given.
mkdir -p "$TMP/hook"
printf '#!/bin/sh\ncat >> "$(dirname "$0")/payloads"\nexit 1\n' > "$TMP/hook/jq"; chmod 755 "$TMP/hook/jq"
cat > "$TMP/type.py" <<'PY'
# type.py <file of lines to type> <command...>: runs the command in a terminal and types each line once the one before is answered.
import os, pty, select, sys, termios, time
lines = open(sys.argv[1], "rb").read().split(b"\n")[:-1]
pid, fd = pty.fork()
if pid == 0:
    os.execv(sys.argv[2], sys.argv[2:])
seen = b""
def until(done, seconds):
    global seen
    end = time.time() + seconds
    while time.time() < end:
        if done(): return True
        if select.select([fd], [], [], 0.05)[0]:
            try: seen += os.read(fd, 65536)
            except OSError: return done()
    return done()
ok = until(lambda: b"type a line" in seen, 60)
for n, line in enumerate(lines, 1):
    # A line over the terminal's own limit gets through only once the program reads key by key.
    until(lambda: not termios.tcgetattr(fd)[3] & termios.ICANON, 3)
    data = line + b"\r"
    while data:
        data = data[os.write(fd, data[:256]):]
        until(lambda: False, 0.01)
    ok = until(lambda: seen.count(b" got: ") >= n, 20) and ok
# macOS holds a killed program until its last output is read, so the terminal closes first.
os.kill(pid, 9); os.close(fd); os.waitpid(pid, 0)
sys.stdout.buffer.write(seen)
sys.exit(0 if ok else 1)
PY
# talk <file of lines> <arguments of claude...>
talk() {
  local lines="$1"; shift
  (cd "$TMP/c/user/work" && env -i HOME="$TMP/c/user" PATH="$TMP/hook:$TMP/c/bin:/usr/bin:/bin" AW_STATE_DIR="$TMP/c/state" LANG=en_US.UTF-8 \
    python3 "$TMP/type.py" "$lines" "$TMP/c/bin/claude" "$@")
}
ID=mate-conversation-1
TRANSCRIPT="$TMP/c/user/.claude/projects/stand-in/$ID.jsonl"
{
  echo 'say "hi" \ to C:\new\n'
  printf 'caf\303\251 \360\237\230\200\n'
  echo "\$(touch $TMP/ran) \`touch $TMP/ran\` ; touch $TMP/ran"
  # Ctrl-V makes the next key part of the text.
  printf 'bell \026\007 and tab \026\t end\n'
  printf '%01500d\n' 7
} > "$TMP/typed"
talk "$TMP/typed" --dangerously-skip-permissions --mcp-config x --session-id "$ID" "a first task" > /dev/null; ok "every line is answered" 0 $?
echo "after a restart" > "$TMP/again"
talk "$TMP/again" --resume "$ID" > /dev/null; ok "and so is a line to the resumed conversation" 0 $?
# As Sindri reads a Claude Code transcript (ClaudeLineReader): type, timestamp and message.content.
said="$(python3 - "$TRANSCRIPT" "$TMP/typed" "$TMP/again" <<'PY' 2>&1
import datetime, json, sys
rows = [json.loads(l) for l in open(sys.argv[1], encoding="utf-8")]
want = [l for f in sys.argv[2:] for l in open(f, encoding="utf-8", newline="\n").read().split("\n")[:-1]]
want = [l.replace("\x16", "") for l in want]
for r in rows: datetime.datetime.strptime(r["timestamp"], "%Y-%m-%dT%H:%M:%SZ")
you = [r["message"]["content"] for r in rows[0::2] if r["type"] == "user"]
answers = [r["message"]["content"] for r in rows[1::2] if r["type"] == "assistant"]
print("you", "as typed" if you == want else repr(you))
print("answers", len([a for a in answers if len(a) == 1 and a[0]["type"] == "text" and a[0]["text"]]), "of", len(rows) // 2)
PY
)"
ok "its transcript holds each line as typed, each with an answer" "$(printf 'you as typed\nanswers 6 of 6')" "$said"
ok "nothing typed was run" no "$([ -e "$TMP/ran" ] && echo yes || echo no)"
# Each answer is followed by the stop a real agent reports, or the Mate stays on "Working..." (issue 6247).
events="$(grep -o '"hook_event_name":"[A-Za-z]*"' "$TMP/hook/payloads" 2> /dev/null | cut -d'"' -f4 | tr '\n' ' ')"
# turns <lines typed>: what one run of the stand-in reports.
turns() { printf 'SessionStart UserPromptSubmit Stop '; local n; for ((n = 0; n < $1; n++)); do printf 'UserPromptSubmit Stop '; done; }
ok "it reports a stop when it starts to wait, and after each answer" "$(turns 5)$(turns 1)" "$events"
has "the hook is told the conversation's id" "\"session_id\":\"$ID\"" "$(cat "$TMP/hook/payloads" 2> /dev/null)"
has "and where its transcript is" "\"transcript_path\":\"$TRANSCRIPT\"" "$(cat "$TMP/hook/payloads" 2> /dev/null)"

echo "The_two_behaviors_a_tester_picks_are_named_in_the_help"
help="$(run --help)"
has "busy" "busy <seconds>" "$help"
has "limit" "'limit'" "$help"

# As Sindri's launch gives them to claude: hook commands in a settings file. This one notes each event and marks a limit as Sindri's does.
mkdir -p "$TMP/c/s/launches"
SETTINGS="$TMP/c/s/launches/l1.settings.json"
python3 - "$SETTINGS" <<'PY'
import json, sys
note = lambda e: 'echo ' + e + ' >> "$AW_SINDRI_HOME/launches/events"'
limit = 'case "$(cat)" in *\'"error":"rate_limit"\'*) printf limit > "$AW_SINDRI_HOME/launches/failed" ;; esac; ' + note("StopFailure")
of = lambda c: [{"hooks": [{"type": "command", "command": c}]}]
json.dump({"hooks": {"UserPromptSubmit": of('{ cat; echo; } >> "$AW_SINDRI_HOME/launches/prompts"; ' + note("UserPromptSubmit")),
    "Stop": of(note("Stop")), "StopFailure": of(limit)}}, open(sys.argv[1], "w"))
PY
# Records how long it was asked to wait and what was reported by then, instead of waiting.
cat > "$TMP/hook/sleep" <<'SLEEP'
#!/bin/sh
d="$(dirname "$0")"
case "$1" in
  [0-9][0-9]) { echo "$1"; grep -o '"hook_event_name":"[A-Za-z]*"' "$d/payloads" | tail -1; tail -1 "$d/../c/s/launches/events"; } > "$d/slept" ;;
  *) exec /bin/sleep "$@" ;;
esac
SLEEP
chmod 755 "$TMP/hook/sleep"
events_of() { grep -o '"hook_event_name":"[A-Za-z]*"' "$TMP/hook/payloads" 2> /dev/null | cut -d'"' -f4 | tr '\n' ' '; }
lines_of() { tr '\n' ' ' < "$1" 2> /dev/null; }
# entries <transcript>: type, error, isApiErrorMessage and the start of the text of each entry.
entries() { python3 -c 'import json,sys
for l in open(sys.argv[1], encoding="utf-8"):
    r=json.loads(l); c=r["message"]["content"]
    print(r["type"], r.get("error", "-"), r.get("isApiErrorMessage", False), (c if isinstance(c, str) else c[0]["text"])[:8])' "$1" 2>&1; }
PROJECTS="$TMP/c/user/.claude/projects/stand-in"

echo "A_busy_stand_in_ends_its_turn_after_the_chosen_time"
rm -f "$TMP/hook/payloads"
echo "busy 90" > "$TMP/busy"
talk "$TMP/busy" --settings "$SETTINGS" --session-id busy-one > /dev/null; ok "the line is answered" 0 $?
ok "it waits the chosen seconds, with the turn still open for both readers" '90 "hook_event_name":"UserPromptSubmit" UserPromptSubmit ' "$(lines_of "$TMP/hook/slept")"
ok "then reports the stop" "SessionStart UserPromptSubmit Stop UserPromptSubmit Stop " "$(events_of)"
ok "also to the hooks of its launch" "Stop UserPromptSubmit Stop " "$(lines_of "$TMP/c/s/launches/events")"
has "which are told the prompt" '"prompt":"busy 90"' "$(cat "$TMP/c/s/launches/prompts" 2> /dev/null)"
ok "the transcript has the message and one answer" "$(printf 'user - False busy 90\nassistant - False I got yo')" "$(entries "$PROJECTS/busy-one.jsonl")"

echo "A_stand_in_at_its_limit_writes_what_Sindri_reads"
rm -f "$TMP/hook/payloads" "$TMP/c/s/launches/events" "$TMP/c/s/launches/failed"
echo "limit" > "$TMP/limit"
talk "$TMP/limit" --settings "$SETTINGS" --session-id limit-one > /dev/null; ok "the line is taken" 0 $?
ok "the transcript ends on the error Claude Code writes" "$(printf 'user - False limit\nassistant rate_limit True You have')" "$(entries "$PROJECTS/limit-one.jsonl")"
ok "StopFailure runs in place of Stop" "Stop UserPromptSubmit StopFailure " "$(lines_of "$TMP/c/s/launches/events")"
ok "and marks the launch" "limit" "$(cat "$TMP/c/s/launches/failed" 2> /dev/null)"
ok "no stop is reported for that turn" "SessionStart UserPromptSubmit Stop UserPromptSubmit " "$(events_of)"

echo "The_start_hook_of_a_launch_runs_and_the_resume_one_only_on_a_resume"
# A session a person opens fresh gets this hook only, and Sindri types nothing to it before the hook ran.
START="$TMP/c/s/launches/l2.start.json"
python3 - "$START" <<'PY'
import json, sys
of = lambda e: {"hooks": [{"type": "command", "command": 'echo ' + e + ' >> "$AW_SINDRI_HOME/launches/events"'}]}
json.dump({"hooks": {"SessionStart": [dict(of("Resumed"), matcher="resume"), of("Started")], "Stop": [of("Stop")]}}, open(sys.argv[1], "w"))
PY
rm -f "$TMP/c/s/launches/events"
talk "$TMP/again" --settings "$START" --session-id start-one > /dev/null; ok "a fresh session answers" 0 $?
ok "it reports its start, then its stops" "Started Stop Stop " "$(lines_of "$TMP/c/s/launches/events")"
rm -f "$TMP/c/s/launches/events"
talk "$TMP/again" --settings "$START" --resume start-one > /dev/null; ok "a resumed one answers" 0 $?
ok "and runs the resume hook too" "Resumed Started Stop Stop " "$(lines_of "$TMP/c/s/launches/events")"

echo "Other_lines_and_other_files_change_nothing"
rm -f "$TMP/hook/payloads" "$TMP/hook/slept" "$TMP/c/s/launches/events"
printf 'busy bees\nbusy 0\nthe limit is near\n' > "$TMP/plain"
cp "$SETTINGS" "$TMP/outside.settings.json"
talk "$TMP/plain" --settings "$TMP/outside.settings.json" --session-id plain-one > /dev/null; ok "every line is answered" 0 $?
ok "no waiting" no "$([ -e "$TMP/hook/slept" ] && echo yes || echo no)"
ok "no error entry" 0 "$(grep -c isApiErrorMessage "$PROJECTS/plain-one.jsonl")"
ok "settings from outside the folder are not run" no "$([ -e "$TMP/c/s/launches/events" ] && echo yes || echo no)"
rm -f "$TMP/hook/sleep" "$TMP/hook/payloads"

echo "A_stand_in_started_by_hand_writes_only_in_the_test_folder"
# Another HOME, no AW_STATE_DIR and no TMPDIR. This jq answers, so the hook goes on to write its file.
mkdir -p "$TMP/elsewhere" "$TMP/answers"
printf '#!/bin/sh\necho "{}"\n' > "$TMP/answers/jq"; chmod 755 "$TMP/answers/jq"
# by_hand <stand-in> <file of lines> <arguments...>
by_hand() {
  local p="$1" lines="$2"; shift 2
  (cd "$TMP/c/user/work" && python3 "$TMP/type.py" "$lines" /usr/bin/env -i HOME="$TMP/elsewhere" \
    PATH="$TMP/answers:$TMP/c/bin:/usr/bin:/bin" LANG=en_US.UTF-8 "$TMP/c/bin/$p" "$@")
}
by_hand claude "$TMP/again" --session-id by-hand > /dev/null; ok "claude answers" 0 $?
# A Tab is part of the text for every other stand-in.
printf 'a\tb\n' > "$TMP/tab"
out="$(by_hand codex "$TMP/tab")"; ok "codex answers" 0 $?
has "and gets a Tab as it is typed" "got: a"$'\t'"b" "$out"
ok "nothing is written in that HOME" "" "$(find "$TMP/elsewhere" -mindepth 1 | sed "s|^$TMP/||" | tr '\n' ' ')"
ok "the transcript is in the test home" yes "$([ -s "$TMP/c/user/.claude/projects/stand-in/by-hand.jsonl" ] && echo yes || echo no)"
ok "and the hook's file in the test state" yes "$([ -f "$TMP/c/state/fleet/claude-code/by-hand.json" ] && echo yes || echo no)"

echo "No_owner_token_is_in_its_environment"
ALLOWED='^(HOME|PATH|SHELL|TERM|LANG|TMPDIR|USER|LOGNAME|DOTNET_ROOT|DOTNET_CLI_TELEMETRY_OPTOUT|AW_SINDRI_HOME|AW_SINDRI_PORT|AW_SINDRI_REMOTE_PORT|AW_STATE_DIR|AW_SINDRI_APP_NO_MCP|AW_TOOLKIT|TMUX_TMPDIR|GIT_CONFIG_GLOBAL|GIT_CONFIG_NOSYSTEM|GIT_SSH_COMMAND|GIT_TERMINAL_PROMPT|PWD|SHLVL|_|OLDPWD|__CF_USER_TEXT_ENCODING|SSH_CONNECTION)='
ok "serve sees allowed names only" "" "$(grep -vE "$ALLOWED" "$ENVF" 2> /dev/null | cut -d= -f1 | tr '\n' ' ')"
ok "none of the owner's values" 0 "$(grep -cE '=(s[1-7]|/s[45])$' "$ENVF" 2> /dev/null)"
ok "its home is the test computer's" "$TMP/c/s" "$(sed -n 's/^AW_SINDRI_HOME=//p' "$ENVF" 2> /dev/null)"
ssh_env="$("$TMP/stubs/ssh" -i "$TMP/c/ssh/check_key" 'env')"
ok "an ssh command sees allowed names only" "" "$(grep -vE "$ALLOWED" <<< "$ssh_env" | cut -d= -f1 | tr '\n' ' ')"
ok "and the test sindri" "$TMP/c/bin/sindri" "$("$TMP/stubs/ssh" -i "$TMP/c/ssh/check_key" 'command -v sindri')"

echo "Stop_ends_only_its_own_processes"
sleep 300 & BYSTANDERS="$!"; other="$!"
# A pid that the records name, but with another start time: a reused pid.
sleep 300 & BYSTANDERS="$BYSTANDERS $!"; reused="$!"
echo "$reused|Thu Jan  1 00:00:00 1970|sshd" >> "$TMP/c/pids"
serve="$(awk -F'|' '$3 == "serve" { print $1 }' "$TMP/c/pids")"
sshd="$(awk -F'|' '$3 == "sshd" { print $1; exit }' "$TMP/c/pids")"
temporal="$(cat "$TMP/stubs/temporal")"
out="$(run stop)"; rc=$?
ok "stop" 0 "$rc"; [ "$rc" = 0 ] || echo "$out"
ok "serve ended" no "$(alive "${serve:-0.0}")"
ok "sshd ended" no "$(alive "${sshd:-0.0}")"
ok "temporal ended" no "$(alive "${temporal:-0.0}")"
ok "another process lives" yes "$(alive "$other")"
ok "a reused pid lives" yes "$(alive "$reused")"
ok "the folder is gone" no "$([ -e "$TMP/c" ] && echo yes || echo no)"
ok "no process still names the folder" "" "$(pgrep -f "$TMP/c/" | tr '\n' ' ')"
out="$(run stop)"; ok "a second stop has nothing to do" 0 $?
run status > /dev/null; ok "status is 1 when nothing runs" 1 $?

echo "Stop_after_a_change_of_time_zone"
ZONE=Pacific/Auckland run start > /dev/null
serve="$(awk -F'|' '$3 == "serve" { print $1 }' "$TMP/c/pids")"; sshd="$(awk -F'|' '$3 == "sshd" { print $1 }' "$TMP/c/pids")"
ZONE=America/New_York run stop > /dev/null
ok "serve ended" no "$(alive "${serve:-0.0}")"
ok "sshd ended" no "$(alive "${sshd:-0.0}")"
# Left over by a red run; the pids are this run's own.
kill "${serve:-}" "${sshd:-}" 2> /dev/null

echo "A_delete_that_fails_can_be_run_again"
run start > /dev/null
mkdir -p "$TMP/c/user/work/kept/inner"; chmod 500 "$TMP/c/user/work/kept"
out="$(run stop)"; rc=$?
ok "stop fails" 1 "$rc"
has "and says so" "could not delete" "$out"
ok "the marker is kept" yes "$([ -f "$TMP/c/.ios-test-computer" ] && echo yes || echo no)"
chmod 700 "$TMP/c/user/work/kept" 2> /dev/null
out="$(run stop)"; ok "a second stop works" 0 $?
ok "the folder is gone" no "$([ -e "$TMP/c" ] && echo yes || echo no)"

echo "A_detached_program_is_named_not_ended"
: > "$TMP/stubs/detach"
run start > /dev/null
left="$(cat "$TMP/stubs/detached")"
out="$(run stop)"; ok "stop does not claim it stopped" 1 $?
has "it names the process" "$left" "$out"
ok "which it did not end" yes "$(alive "$left")"
ok "the folder stays" yes "$([ -d "$TMP/c" ] && echo yes || echo no)"
kill "$left" 2> /dev/null; rm "$TMP/stubs/detach"
out="$(run stop)"; ok "once it is gone, stop works" 0 $?

echo "A_failed_start_keeps_the_records_of_what_it_could_not_end"
: > "$TMP/stubs/nologin"
# A shell in which no signal gets through, so ending fails without harm to anything.
echo 'kill() { case "$1" in -TERM | -KILL) return 1 ;; *) command kill "$@" ;; esac; }' > "$TMP/nokill"
out="$(BASH_ENV="$TMP/nokill" run start)"; ok "start fails" 1 $?
sshd="$(awk -F'|' '$3 == "sshd" { print $1 }' "$TMP/c/pids")"
ok "the sshd it could not end is still recorded" yes "$(alive "${sshd:-0.0}")"
rm "$TMP/stubs/nologin"
run stop > /dev/null
ok "and a later stop ends it" no "$(alive "${sshd:-0.0}")"
kill "${sshd:-}" 2> /dev/null

echo "A_start_over_a_kept_folder_changes_nothing_outside_it"
: > "$TMP/stubs/nologin"
run start > /dev/null
before="$(state_of "$TMP/owner-bin/tmux" "$TMP/owner-bin/jq")"
run start > /dev/null
ok "the programs behind tmux and jq are as before" "$before" "$(state_of "$TMP/owner-bin/tmux" "$TMP/owner-bin/jq")"
ok "no link leads to them" "" "$(find "$TMP/c/bin" -type l | tr '\n' ' ')"
rm "$TMP/stubs/nologin"
# Links that something left in the folder, where start and stop write.
mkdir -p "$TMP/outside/dir"
for f in a b c d e; do echo "outside $f" > "$TMP/outside/$f"; chmod 644 "$TMP/outside/$f"; done
before="$(state_of "$TMP"/outside/?)"
plant() { rm -rf "${TMP:?}/c/$2"; ln -s "$TMP/outside/$1" "$TMP/c/$2"; }
echo "$TMP/c" > "$TMP/outside/f"; chmod 644 "$TMP/outside/f"
before="$(state_of "$TMP"/outside/?)"
plant f .ios-test-computer; plant a bin/tmux; plant b bin/claude; plant c user/.gitconfig; plant d log/serve.log; plant e state/launcher.json; plant dir tmp
out="$(run start)"; ok "start over them" 0 $?
ok "what they pointed at is as before" "$before" "$(state_of "$TMP"/outside/?)"
plant a log/stop.log; plant b pids.kept
run stop > /dev/null
ok "and after stop" "$before" "$(state_of "$TMP"/outside/?)"
ok "nothing was made outside" "" "$(ls -A "$TMP/outside/dir")"

echo "A_start_that_is_refused_touches_nothing"
mkdir -p "$TMP/owner/.agentic-workflow/cache/bin/temporal-0.0.0"
link="$TMP/c/state/cache/bin/temporal-0.0.0"
echo "$$" > "$TMP/stubs/slow"
run start > "$TMP/first.log" & first=$!
# Until it is in the middle, or has ended: no time limit, a busy computer is slow.
while [ ! -e "$TMP/stubs/inside" ] && kill -0 "$first" 2> /dev/null; do sleep 0.1; done
ok "the first start is in the middle" yes "$([ -e "$TMP/stubs/inside" ] && echo yes || cat "$TMP/first.log")"
# A first start that never got inside: the second one must not wait there in its place.
[ -e "$TMP/stubs/inside" ] || rm "$TMP/stubs/slow"
ok "the first start has its Temporal link" yes "$([ -L "$link" ] && echo yes || echo no)"
out="$(run start)"; ok "a second, overlapping start is refused" 2 $?
has "and says why" "another start runs" "$out"
ok "the first one's link is still there" yes "$([ -L "$link" ] && echo yes || echo no)"
rm -f "$TMP/stubs/slow"; wait "$first"; ok "the first start finishes" 0 $?
run stop > /dev/null

echo "A_path_with_a_space_and_an_apostrophe"
ODD="$TMP/o'neil s repo"
mkdir -p "$ODD/scripts" "$ODD/build"
cp "$SCRIPT" "$ODD/scripts/"; cp "$TMP/stubs/sindri" "$ODD/build/"
out="$(UNDER_TEST="$ODD/scripts/ios-test-computer.sh" BUILD="$ODD/build/sindri" run start)"; rc=$?
ok "start" 0 "$rc"; [ "$rc" = 0 ] || echo "$out"
ok "the toolkit folder arrives whole" "$ODD" "$(sed -n 's/^AW_TOOLKIT=//p' "$TMP/c/s/env.txt" 2> /dev/null)"
for f in bin/sindri bin/claude bin/tmux ssh/command; do bash -n "$TMP/c/$f" 2> /dev/null; ok "$f is a script a shell can read" 0 $?; done
has "the stand-in names the hook by that path" "o'\\''neil s repo/config/hooks/fleet-state.sh" "$(cat "$TMP/c/bin/claude" 2> /dev/null)"
run stop > /dev/null

echo "macOS refuses a user's sshd"
: > "$TMP/stubs/refuse"
out="$(run start)"; ok "start fails" 1 $?
has "and says so" "refused the ssh server" "$out"
ok "no serve is left" 1 "$(run status > /dev/null; echo $?)"
rm "$TMP/stubs/refuse"; run stop > /dev/null
if command -v lsof > /dev/null || [ -x /usr/sbin/lsof ]; then
  echo "0.0.0.0" > "$TMP/stubs/listen"
  out="$(run start)"; ok "an sshd that listens wider is stopped" 1 $?
  has "and named" "loopback" "$out"
  rm "$TMP/stubs/listen"; run stop > /dev/null
fi
ok "the owner's home and ~/.ssh are still unchanged" "$BEFORE" "$(owner_files)"

echo "ios-test-computer.test.sh: $PASS passed, $FAIL failed"
[ "$FAIL" = 0 ]
