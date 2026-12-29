#!/usr/bin/env bash
# Tests for config/hooks/detect-secrets.sh (#4765). Run: bash config/hooks/tests/detect-secrets.test.sh
# A block exits 2 with the reason on stderr (Claude Code shows only stderr on a deny) and nothing on stdout.
# Secrets are built from pieces so the secret scrubber finds none in this file.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/detect-secrets.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"

# run_hook <command>: sets rc, out (stdout), err (stderr).
run_hook() {
  local payload; payload="$(jq -nc --arg c "$1" '{tool_name:"Bash",tool_input:{command:$c}}')"
  printf '%s' "$payload" | bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
blocked() {
  run_hook "$2"
  check "$1: blocked (exit 2)" "$rc" "2"
  check "$1: BLOCKED line on stderr" "$(printf '%s' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1: Suggestion line on stderr" "$(printf '%s' "$err" | grep -c '^Suggestion:')" "1"
  check "$1: nothing on stdout" "$out" ""
}

blocked "AWS key" "echo AKIA""ABCDEFGHIJKLMNOP"
blocked "GitHub token" "echo gh""p_$(printf 'a%.0s' $(seq 36))"
blocked "Bearer token" "curl -H 'Authorization: Bearer ""abcdefghijklmnopqrstuvwxyz' https://x.test"
blocked "secret assignment" "export API_KEY=""abcdefghijklmnopqrstuvwxyz"


# --- a tool the hook needs fails: the command is blocked, never let through ---
# says_probe <row> <tool> <stderr>: the Suggestion line asks the person to run a probe, and a healthy tool answers ok to it.
# macOS sed and cat exit 1 on --version, so a probe of that form calls a healthy tool broken.
says_probe() {
  local probe
  case "$2" in awk) probe='echo ok | awk 1' ;; sed) probe='echo ok | sed -n p' ;; grep) probe='echo ok | grep ok' ;; cat) probe='echo ok | cat' ;; esac
  check "$1: asks the person to run \"$probe\"" \
    "$(printf '%s\n' "$3" | grep -cF "Suggestion: ask the person to run \`$probe\` in their own terminal, because your shell is blocked. It must answer ok")" "1"
  check "$1: the probe answers ok" "$(sh -c "$probe" 2>&1)" "ok"
}
# broken <tool> <how>: a stand-in first on PATH fails that way while the hook reads a secret.
broken() {
  local payload stub="$WORK/stub"
  payload="$(jq -nc --arg c "echo AKIA""ABCDEFGHIJKLMNOP" '{tool_name:"Bash",tool_input:{command:$c}}')"
  mkdir -p "$stub"; printf '#!/bin/sh\n%s\n' "$2" > "$stub/$1"; chmod +x "$stub/$1"
  printf '%s' "$payload" | PATH="$stub:$PATH" bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
  rc=$?; rm "$stub/$1"
  check "$1 $2: blocked (exit 2)" "$rc" "2"
  check "$1 $2: one BLOCKED line" "$(grep -c '^BLOCKED:' "$WORK/err")" "1"
  check "$1 $2: names the hook and the tool" "$(grep -c "^BLOCKED: detect-secrets could not check the command: $1 failed\.$" "$WORK/err")" "1"
  says_probe "$1 $2" "$1" "$(cat "$WORK/err")"
}
for how in 'exit 2' 'exit 127' 'kill -9 $$'; do broken grep "$how"; done
for tool in sed cat; do for how in 'exit 1' 'kill -9 $$'; do broken "$tool" "$how"; done; done

# --- bytes and locales: the hook reads any byte in every locale ---
# jq 1.7 turns invalid UTF-8 into U+FFFD. Another jq may pass the raw bytes, and then macOS awk stops ("multibyte
# conversion failure") and macOS grep matches nothing past the bad byte. This stand-in prints the command's bytes as they are.
mkdir -p "$WORK/shim"
cat > "$WORK/shim/jq" <<'SH'
#!/bin/sh
for a in "$@"; do case "$a" in *tool_input.command*) cat > /dev/null; cat "$RAW_COMMAND"; exit 0 ;; esac; done
exec "$REAL_JQ" "$@"
SH
chmod +x "$WORK/shim/jq"
REAL_JQ="$(command -v jq)"
# in_locale <C|en_US.UTF-8|unset> <command> <raw|jq>: sets rc and err.
in_locale() {
  local loc=(LC_ALL="$1") path="$PATH" payload
  [ "$1" != unset ] || loc=(-u LC_ALL -u LC_CTYPE -u LANG)
  [ "$3" != raw ] || path="$WORK/shim:$PATH"
  printf '%s' "$2" > "$WORK/raw"
  payload="$(jq -nc --arg c "$2" '{tool_name:"Bash",tool_input:{command:$c}}')"
  printf '%s' "$payload" | env "${loc[@]}" PATH="$path" REAL_JQ="$REAL_JQ" RAW_COMMAND="$WORK/raw" "$BASH" "$HOOK" > /dev/null 2> "$WORK/err"
  rc=$?; err="$(cat "$WORK/err")"
}
E=$'\xc3\xa9' I=$'\xc3\xaf' BAD=$'\xe9' HALF=$'\xc3'
LOCALES=(C unset)
if locale -a 2>/dev/null | grep -Ei '^en_US\.utf-?8$' >/dev/null; then LOCALES+=(en_US.UTF-8)
else echo "skip - en_US.UTF-8 is not installed: its rows did not run"; fi
for loc in "${LOCALES[@]}"; do
  for via in jq raw; do
    for cmd in "echo $E $I" "echo $BAD$HALF"; do
      in_locale "$loc" "$cmd" "$via"
      check "$loc, $via: allowed: $(printf %q "$cmd")" "$rc" "0"
    done
    for cmd in "echo $E AKIA""ABCDEFGHIJKLMNOP" "echo $BAD AKIA""ABCDEFGHIJKLMNOP" "curl $BAD -H 'Authorization: Bearer ""abcdefghijklmnopqrstuvwxyz' https://x.test" "export $BAD API_KEY=""abcdefghijklmnopqrstuvwxyz"; do
      in_locale "$loc" "$cmd" "$via"
      check "$loc, $via: blocked: $(printf %q "$cmd")" "$rc $(printf '%s' "$err" | LC_ALL=C grep -c '^BLOCKED:')" "2 1"
    done
  done
done

# A space that is not ASCII: \s matched these in a UTF-8 locale, so they still separate words.
SPACES=($'\xc2\xa0' $'\xe1\x9a\x80' $'\xe2\x80\x80' $'\xe2\x80\x83' $'\xe2\x80\x8a' $'\xe2\x80\xa8' $'\xe2\x80\xaf' $'\xe2\x81\x9f' $'\xe3\x80\x80')
for loc in "${LOCALES[@]}"; do
  for s in "${SPACES[@]}"; do
    for cmd in "curl -H 'Authorization: Bearer$s""abcdefghijklmnopqrstuvwxyz' https://x.test" "export API_KEY$s=$s""abcdefghijklmnopqrstuvwxyz"; do
      in_locale "$loc" "$cmd" jq
      check "$loc: blocked with a wide space: $(printf %q "$cmd")" "$rc $(printf '%s' "$err" | LC_ALL=C grep -c '^BLOCKED:')" "2 1"
    done
  done
done

run_hook "ls -la"
check "plain command: allowed (exit 0)" "$rc" "0"
check "plain command: no output" "$out$err" ""
exit $fail
