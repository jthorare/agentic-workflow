#!/usr/bin/env bash
# The UI fixture never reaches a real agent CLI (#5650). Run: bash scripts/tests/sindri-ui-fixture-agents.test.sh
# No dotnet, no real sindri and no model: the "real" CLIs are scripts on PATH that write down each call, and the stub SINDRI makes the
# calls serve makes by itself. tests/ui-checks/gh-5650-fixture-no-models.sh is the same check against a built sindri.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"
FIXTURE="$ROOT/scripts/sindri-ui-fixture.sh"
fail=0

check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
contains() { # $1 name, $2 haystack, $3 needle
  case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  missing: $3"; echo "  in:      $2"; fail=1 ;; esac
}
absent() { case "$2" in *"$3"*) echo "not ok - $1"; echo "  found: $3"; fail=1 ;; *) echo "ok - $1" ;; esac; }

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export TMPDIR="$WORK/tmp" AW_STATE_DIR="$WORK/state"
mkdir -p "$TMPDIR" "$AW_STATE_DIR" "$WORK/real" "$WORK/bin"

REAL="$WORK/real-calls"; : > "$REAL"
for name in claude codex cursor-agent agy gh; do
  printf '#!/bin/sh\necho "%s $*" >> "%s"\n' "$name" "$REAL" > "$WORK/real/$name"; chmod +x "$WORK/real/$name"
done
# The Mac keychain tool: it would print the owner's Jev key.
printf '#!/bin/sh\necho "security $*" >> "%s"\necho real-answer\n' "$WORK/keychain" > "$WORK/real/security"; chmod +x "$WORK/real/security"; : > "$WORK/keychain"
export PATH="$WORK/real:$PATH"

# What serve does on its own: three model lists at start, and the calls named in STUB_ASKS ('|' between them).
export STUB_LOG="$WORK/calls"; : > "$STUB_LOG"
cat > "$WORK/bin/sindri" <<'EOF2'
#!/usr/bin/env bash
echo "$*" >> "$STUB_LOG"
case "$*" in
  "profile validate --json") echo '{"valid":true,"hash":"abcdef0123456789"}' ;;
  "--headless")
    printf '%s|%s|%s\n' "${AW_JUDGE_JEV_URL-unset}" "${AW_JUDGE_JEV_REGION-unset}" "${TYPESAFE_API_KEY-unset}" >> "$STUB_LOG.jev"
    [ -z "${STUB_JEV:-}" ] || python3 -I -c '
import sys, urllib.request
try: urllib.request.urlopen(urllib.request.Request(sys.argv[1], data=sys.argv[2].encode()), timeout=5)
except Exception as e: print(e)' "$AW_JUDGE_JEV_URL" "$STUB_JEV" >> "$STUB_LOG.answer"
    codex debug models; cursor-agent --list-models; agy models
    IFS='|' read -r -a asks <<< "${STUB_ASKS:-}"
    for a in "${asks[@]}"; do read -r -a words <<< "$a"; "${words[@]}"; done ;;
  "services pause "*) [ -z "${STUB_NO_PAUSE:-}" ] || { echo "SND-SVC-404 no such service" >&2; exit 2; } ;;
esac
exit 0
EOF2
chmod +x "$WORK/bin/sindri"
export SINDRI="$WORK/bin/sindri"
fixture() { local home="$1"; shift; AW_SINDRI_HOME="$home" bash "$FIXTURE" "$@"; }

# --- up: everything serve starts by itself is off ---
A="$TMPDIR/a"; mkdir -p "$A"
fixture "$A" up >/dev/null 2>&1; check "up exits 0 with only the three model lists" "$?" "0"
check "up reaches no real CLI" "$(cat "$REAL")" ""
profile="$(cat "$A/profile/profile.yaml")"
contains "the profile turns labeling off" "$profile" "labeling: { enabled: false }"
for s in context-map-refresh context-concept-scan; do
  contains "the profile names $s (a built-in service can be paused only then)" "$profile" "  $s: "
  contains "up pauses $s" "$(cat "$STUB_LOG")" "services pause $s"
done
out="$(fixture "$A" agent-calls 2>&1)"; check "agent-calls exits 0 after the model lists" "$?" "0"
check "agent-calls names nothing" "$out" ""
fixture "$A" down >/dev/null 2>&1; check "down exits 0" "$?" "0"
out="$(STUB_NO_PAUSE=1 fixture "$TMPDIR/np" up 2>&1)"; check "up fails when a service can't be paused" "$([ "$?" -ne 0 ] && echo yes || echo no)" "yes"
contains "that failure names the service" "$out" "context-map-refresh"

# --- any other call fails the run, whichever CLI it is ---
for ask in "claude -p label" "codex exec label" "cursor-agent -p label" "agy -p label" "gh auth status" "codex debug models extra"; do
  H="$TMPDIR/call-${ask%% *}-${#ask}"; mkdir -p "$H"
  STUB_ASKS="$ask" fixture "$H" up >/dev/null 2>&1
  out="$(fixture "$H" items 2>&1)"; check "after '$ask' the next verb fails" "$?" "2"
  contains "the failure names '$ask'" "$out" "$ask"
  out="$(fixture "$H" agent-calls 2>&1)"; check "agent-calls exits 1 after '$ask'" "$?" "1"
  : > "$STUB_LOG"
  out="$(fixture "$H" down 2>&1)"; check "down fails after '$ask'" "$?" "2"
  contains "down still stops the control plane after '$ask'" "$(cat "$STUB_LOG")" "stop"
  fixture "$H" up >/dev/null 2>&1; check "a second up doesn't wipe '$ask'" "$?" "2"
done
check "no real CLI was reached" "$(cat "$REAL")" ""

# --- the failure names who asked ---
# Serve gives claude and codex the prompt on stdin and cursor-agent as an argument.
opening() { # $1 the prompt's opening, $2 the caller
  local home calls
  home="$(mktemp -d "$TMPDIR/who-XXXXXX")"
  fixture "$home" up >/dev/null 2>&1
  printf '%s\nmore\n' "$1" | "$home/ui-fixture-agents/bin/claude" -p --output-format json >/dev/null 2>&1
  printf '%s\nmore\n' "$1" | "$home/ui-fixture-agents/bin/codex" exec --json -- - >/dev/null 2>&1
  "$home/ui-fixture-agents/bin/cursor-agent" -p "$1" >/dev/null 2>&1
  calls="$(fixture "$home" agent-calls 2>&1)"
  check "claude, codex and cursor-agent name '$2'" "$(grep -cF "$2: " <<< "$calls")" "3"
  contains "a verb's failure names '$2'" "$(fixture "$home" items 2>&1)" "$2: claude"
  check "'$1' is still a prompt in src/Context" "$(grep -rlF --include='*.cs' -- "$1" "$ROOT/src/Context" | wc -l | awk '{print ($1 > 0)}')" "1"
}
opening "Name each group of related source files as one feature" "context-map-refresh (feature names)"
opening "Name each group of related features as one core concept" "context-map-refresh (concept names)"
opening "A product map was proposed by tools" "context-map-refresh (cleanup)"
opening "Below is a map of a software product" "context-concept-scan"
opening "You extract the decisions a tracker record states" "index-decisions"
opening "Two decisions were recorded about the same part" "index-decisions"
opening "These records come from different tools" "index-decisions (concept names)"
opening "Order these search results by how useful" "a context query"
opening "Decide for each numbered product area" "a context query"
contains "a call with another text is an unknown caller" "$(fixture "$TMPDIR/call-claude-15" agent-calls 2>&1)" "unknown caller: claude -p label"

# --- Jev, the paid model serve asks over HTTP (#5669) ---
# Opening a pull request asks it with no CLI in between. The box's own setting is not loopback here, and .invalid never resolves: a red test sends nothing.
export AW_JUDGE_JEV_URL=https://jev.invalid/ AW_JUDGE_JEV_REGION=us TYPESAFE_API_KEY=box-key
jev_env() { tail -1 "$STUB_LOG.jev" 2>/dev/null; }
loopback() { case "$1" in http://127.0.0.1:[1-9]*/"|unset|unset") echo yes ;; *) echo "no: $1" ;; esac; }
J="$TMPDIR/jev"; mkdir -p "$J"
fixture "$J" up >/dev/null 2>&1; check "up exits 0 with the box's Jev settings in the environment" "$?" "0"
check "serve gets a loopback Jev, no region and no key" "$(loopback "$(jev_env)")" "yes"
fixture "$J" agent-calls >/dev/null 2>&1; check "a Jev nobody asked is no call" "$?" "0"
printf '{"url":"http://127.0.0.1:7999"}\n' > "$J/control.json"
STUB_JEV='{"model":"jev","questions":{"q":{"type":"choice","instructions":"Rate each changed file\nfor review"}}}' fixture "$J" reviews down >/dev/null 2>&1
check "a restart by another verb gets the same block" "$(loopback "$(jev_env)")" "yes"
contains "a Jev call is refused" "$(cat "$STUB_LOG.answer" 2>/dev/null)" "503"
out="$(fixture "$J" agent-calls 2>&1)"; check "agent-calls exits 1 after a Jev call" "$?" "1"
contains "it names Jev and what was asked" "$out" "Jev, the paid model over HTTP: jev POST / Rate each changed file"
out="$(fixture "$J" items 2>&1)"; check "after a Jev call the next verb fails" "$?" "2"
out="$(fixture "$J" down 2>&1)"; check "down fails after a Jev call" "$?" "2"
port="$(jev_env | sed 's/.*127.0.0.1:\([0-9]*\).*/\1/')"
gone=no; for _ in $(seq 50); do (exec 3<>"/dev/tcp/127.0.0.1/$port") 2>/dev/null || { gone=yes; break; }; sleep 0.1; done
check "down ends the stand-in for Jev" "$gone" "yes"
unset AW_JUDGE_JEV_URL AW_JUDGE_JEV_REGION TYPESAFE_API_KEY
# A Mac runner with slow DNS took longer to name 127.0.0.1 than the fixture waits, so every verb failed (#7593). This python3 hangs on that lookup.
mkdir -p "$WORK/slow-dns"
cat > "$WORK/slow-dns/python3" <<EOF
#!/usr/bin/env bash
[ "\$2" = -c ] || exec "$(command -v python3)" "\$@"
code="\$3"; shift 3
exec "$(command -v python3)" -I -c "import socket, time
socket.getfqdn = lambda *a: time.sleep(60) or str()
\$code" "\$@"
EOF
chmod +x "$WORK/slow-dns/python3"
D="$TMPDIR/slow-dns"; mkdir -p "$D"
PATH="$WORK/slow-dns:$PATH" fixture "$D" up >/dev/null 2>&1; check "the stand-in for Jev starts on a box that can't look up a host name" "$?" "0"
fixture "$D" down >/dev/null 2>&1
: > "$WORK/keychain"
"$J/ui-fixture-agents/bin/security" find-generic-password -s agentic-workflow-typesafe -a TYPESAFE_API_KEY -w >/dev/null 2>&1
check "the keychain gives no Jev key (exit 44, as for no entry)" "$?" "44"
check "the real keychain tool is not asked for it" "$(cat "$WORK/keychain")" ""
check "any other keychain question still reaches the real tool" "$("$J/ui-fixture-agents/bin/security" list-keychains 2>/dev/null)" "real-answer"

# --- a restart by another verb keeps the stubs ---
B="$TMPDIR/b"; mkdir -p "$B"
fixture "$B" up >/dev/null 2>&1
printf '{"url":"http://127.0.0.1:7999"}\n' > "$B/control.json"
STUB_ASKS="claude -p again" fixture "$B" reviews down >/dev/null 2>&1
check "a restart reaches no real CLI" "$(cat "$REAL")" ""
contains "the restart's call is on record" "$(fixture "$B" agent-calls 2>&1)" "claude -p again"

# --- a check that needs labels asks for them, with its own stub CLIs ---
L="$TMPDIR/l"; mkdir -p "$L/label-bin"
printf '#!/bin/sh\necho "labels $*" >> "%s"\n' "$WORK/label-calls" > "$L/label-bin/claude"; chmod +x "$L/label-bin/claude"
: > "$STUB_LOG"
FIXTURE_LABELING="$L/label-bin" STUB_ASKS="claude -p label" fixture "$L" up >/dev/null 2>&1; check "up with FIXTURE_LABELING exits 0" "$?" "0"
check "the check's own stub answers" "$(cat "$WORK/label-calls" 2>&1)" "labels -p label"
absent "labeling stays on" "$(cat "$L/profile/profile.yaml")" "enabled: false"
absent "no service is paused" "$(cat "$STUB_LOG")" "services pause"
printf '{"url":"http://127.0.0.1:7999"}\n' > "$L/control.json"
STUB_ASKS="claude -p later" fixture "$L" reviews down >/dev/null 2>&1; check "a later verb needs no flag" "$?" "0"
check "a later restart keeps the check's stub" "$(tail -1 "$WORK/label-calls")" "labels -p later"
STUB_ASKS="codex exec label" fixture "$L" reviews down >/dev/null 2>&1
fixture "$L" agent-calls >/dev/null 2>&1; check "a CLI the check didn't stub is still refused" "$?" "1"
O="$TMPDIR/o"; mkdir -p "$O"
out="$(FIXTURE_LABELING="$WORK/real" fixture "$O" up 2>&1)"; check "stubs outside the home are refused (they may be the real CLIs)" "$?" "2"
contains "that refusal names the variable" "$out" "FIXTURE_LABELING"
check "still no real CLI was reached" "$(cat "$REAL")" ""

# --- every UI check ends red when a call came after its last verb ---
# The check ends well; only the shared cleanup can turn it red. $1 the calls on record, $2 the check's own exit code.
ends() {
  local home; home="$(mktemp -d "$TMPDIR/ends-XXXXXX")"; mkdir -p "$home/ui-fixture-agents"
  printf '%s' "$1" > "$home/ui-fixture-agents/calls.txt"
  cat > "$WORK/some-check.sh" <<EOF3
FIXTURE="$FIXTURE"
source "$ROOT/tests/ui-checks/fixture-lib.sh"
cleanup() { fixture_down; }
trap cleanup EXIT
exit $2
EOF3
  AW_SINDRI_HOME="$home" bash "$WORK/some-check.sh" 2>&1; echo "exit $?"
}
: > "$STUB_LOG"
out="$(ends $'codex debug models\nclaude -p late\n' 0)"
contains "a passing check with a late call exits 1" "$out" "exit 1"
contains "it names the check, the caller and the call" "$out" "FAIL: some-check: an agent CLI or Jev was called (#5650; a stub answered, nothing was spent): unknown caller: claude -p late"
contains "the control plane was stopped first" "$(cat "$STUB_LOG")" "stop"
check "a check with only model lists keeps its exit 0" "$(ends $'codex debug models\n' 0)" "exit 0"
check "a setup failure keeps its exit 2" "$(ends "" 2)" "exit 2"
for f in "$ROOT"/tests/ui-checks/*.sh "$ROOT"/tests/ui-ux/*.sh; do
  grep -q 'sindri-ui-fixture\.sh' "$f" || continue
  n="${f#"$ROOT"/tests/}"
  case "$n" in ui-checks/fixture-lib.sh) continue ;; esac
  # It sources context-lib.sh, whose ctx_cleanup does it (e2e-lib.sh sources that and calls it), or fixture-lib.sh and calls one of its two functions.
  if grep -qE '^ *(source|\.) .*(context|e2e)-lib\.sh' "$f" ||
    { grep -qE '^ *(source|\.) .*fixture-lib\.sh' "$f" && grep -qE "^ *(trap '|cleanup\(\) \{ )?fixture_(down|asked)" "$f"; }; then used=yes; else used=no; fi
  check "$n ends through the shared cleanup" "$used" "yes"
done

[ "$fail" -eq 0 ] && echo "all passed"
exit "$fail"
