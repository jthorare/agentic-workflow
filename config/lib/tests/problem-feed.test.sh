#!/usr/bin/env bash
# Tests for config/lib/problem-feed.sh (issue 4664): the shared writer of $AW_STATE_DIR/problem-feed/<producer>/<session>.json
# (docs/hooks/problem-feed.md), and the 24 h sweep of those files in config/hooks/turn-origin.sh.
# Never touches the real HOME. Run: bash config/lib/tests/problem-feed.test.sh
set -uo pipefail

# BSD paste (macOS) needs a file operand: with none it prints "usage: paste ..." and exits 1. This function
# makes the Linux run behave the same, so a bare `paste -sd' '` or `paste -s -d ' '` goes red here too (#5193, #5202).
# Options: -s, -d X (two words), -dX, combined -sd X, and -- ends them. A lone - is a file operand (stdin).
paste() {
  local a rest
  local args=("$@") i=0 n=$#
  while [ "$i" -lt "$n" ]; do
    a="${args[$i]}"
    case "$a" in
      --) i=$((i + 1)); break ;;
      -) break ;;
      -*)
        # A cluster like -sd: a "d" ends the cluster's flags; text after it is the delimiter, none means the next word is.
        rest="${a#-}"; rest="${rest%%d*}"
        if [ "$rest" != "${a#-}" ] && [ "${a#-"$rest"d}" = "" ]; then i=$((i + 1)); fi ;;
      *) break ;;
    esac
    i=$((i + 1))
  done
  if [ "$i" -lt "$n" ]; then command paste "$@"; return; fi
  echo "usage: paste [-s] [-d delimiters] file ..." >&2; return 1
}
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LIB="$DIR/../problem-feed.sh"
TURN="$DIR/../../hooks/turn-origin.sh"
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
unset AW_JUDGE_CHILD AW_PROVIDER
F="$AW_STATE_DIR/problem-feed/demo/s-1.json"

# The paste shim above: an inline delimiter that is the letter d is a delimiter, not the option (#5208).
printf 'a\nb\n' > "$WORK/two-lines"
check "paste shim: -sdd FILE joins with the letter d" "$(paste -sdd "$WORK/two-lines" 2>&1)" "adb"
check "paste shim: -s -dd FILE joins with the letter d" "$(paste -s -dd "$WORK/two-lines" 2>&1)" "adb"
check "paste shim: -sd d FILE joins with the letter d" "$(paste -sd d "$WORK/two-lines" 2>&1)" "adb"
check "paste shim: a bare -sd' ' still prints usage" "$(paste -sd' ' 2>&1 < "$WORK/two-lines" | head -1)" "usage: paste [-s] [-d delimiters] file ..."

# update <producer> <sid> <jq program> [jq args]: sources the lib in a subshell and runs one update.
update() { ( . "$LIB" && pf_update "$@" ); }
ADD='.problems["k"] = {key: "s-1|demo-kind|res|demo/1", kind: "demo-kind", resource: "res", tool: "", failures: ((.problems["k"].failures // 0) + 1), denies: 0, advisories: 1}'

update demo s-1 "$ADD"; RC=$?
check "a first update makes the file: exit 0" "$RC" "0"
check "the file has the retry guard's shape" "$(jq -r '[.version, .policy, .session, (.provider | length > 0), (.updatedAt | length > 0), (.problems | type)] | @tsv' "$F" 2> /dev/null)" "$(printf '1\tdemo/1\ts-1\ttrue\ttrue\tobject')"
check "the problem carries key, kind, resource, tool and counts" "$(jq -c '.problems.k | [.key, .kind, .resource, .tool, .failures, .denies, .advisories]' "$F" 2> /dev/null)" '["s-1|demo-kind|res|demo/1","demo-kind","res","",1,0,1]'
update demo s-1 "$ADD"
check "a second update reads the file and adds to it" "$(jq -r '.problems.k.failures' "$F" 2> /dev/null)" "2"
update demo s-1 '.problems = {}'
check "an update can empty the problems" "$(jq -c '.problems' "$F" 2> /dev/null)" "{}"
check "no temp file and no lock folder is left" "$(ls -A "$AW_STATE_DIR/problem-feed/demo")" "s-1.json"

printf 'not json' > "$F"
update demo s-1 "$ADD"
check "a corrupt file is replaced by a fresh one" "$(jq -r '.problems.k.failures' "$F" 2> /dev/null)" "1"
printf '{"version":9,"policy":"demo/1","problems":{"x":{}}}' > "$F"
update demo s-1 "$ADD"
check "a file of another version is replaced by a fresh one" "$(jq -c '[.version, (.problems | keys)]' "$F" 2> /dev/null)" '[1,["k"]]'

update demo s-1 '.problems = {}'
for i in 1 2 3 4 5 6; do update demo s-1 "$ADD" & done
wait
check "6 parallel writers all land (the lock holds)" "$(jq -r '.problems.k.failures' "$F" 2> /dev/null)" "6"

update other s-2 "$ADD"
check "each producer has its own folder and policy" "$(jq -r '.policy' "$AW_STATE_DIR/problem-feed/other/s-2.json" 2> /dev/null)" "other/1"
update demo '../evil' "$ADD"; RC=$?
check "a session id that names a path is refused and writes nothing" "$RC:$(ls "$AW_STATE_DIR/problem-feed" | paste -sd' ' -)" "1:demo other"

# The sweep: turn-origin removes feed files older than 24 h and keeps newer ones.
OLD="$AW_STATE_DIR/problem-feed/demo/s-old.json"; echo '{}' > "$OLD"
touch -d '-3 days' "$OLD" 2> /dev/null || touch -t "$(date -v-3d +%Y%m%d%H%M.%S 2> /dev/null)" "$OLD"
printf '%s' '{"prompt":"hi","session_id":"s-x"}' | bash "$TURN" > /dev/null 2>&1
check "turn-origin sweeps a feed file older than 24 h" "$([ -e "$OLD" ] && echo kept || echo gone)" "gone"
check "turn-origin keeps a fresh feed file" "$([ -e "$F" ] && echo kept || echo gone)" "kept"

# Orphan temp files a killed writer leaves (<sid>.json.tmp.<pid>) go on the same 24 h rule.
OT_OLD="$AW_STATE_DIR/problem-feed/demo/s-old.json.tmp.4242"; OT_NEW="$AW_STATE_DIR/problem-feed/demo/s-new.json.tmp.4243"
echo '{}' > "$OT_OLD"; echo '{}' > "$OT_NEW"
touch -d '-3 days' "$OT_OLD" 2> /dev/null || touch -t "$(date -v-3d +%Y%m%d%H%M.%S 2> /dev/null)" "$OT_OLD"
printf '%s' '{"prompt":"hi","session_id":"s-x"}' | bash "$TURN" > /dev/null 2>&1
check "turn-origin sweeps an orphan temp file older than 24 h" "$([ -e "$OT_OLD" ] && echo kept || echo gone)" "gone"
check "turn-origin keeps a fresh temp file" "$([ -e "$OT_NEW" ] && echo kept || echo gone)" "kept"

exit "$fail"
