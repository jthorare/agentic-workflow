#!/usr/bin/env bash
# Tests for config/hooks/rtk-rewrite.sh (#3778). Run: bash config/hooks/tests/rtk-rewrite.test.sh
# Claude Code reads stdout as ONE JSON document, and the rewrite applies to the command's start only:
# a heredoc script followed by a `git diff` line gets no rewrite; a rewritable first line with more lines after it gives one document.
set -uo pipefail
unset AW_SINDRI_LAUNCH   # the rows below it are a plain session's; the strict rows set it themselves
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/rtk-rewrite.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
WORK="$(mktemp -d)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
mkdir -p "$WORK/bin"
printf '#!/usr/bin/env bash\nexit 0\n' > "$WORK/bin/rtk"; chmod +x "$WORK/bin/rtk"

# run <command>: sets out (stdout) and rc.
run() {
  local payload; payload="$(jq -nc --arg c "$1" '{tool_name:"Bash",tool_input:{command:$c}}')"
  out="$(printf '%s' "$payload" | PATH="$WORK/bin:$PATH" bash "$HOOK" 2> /dev/null)"; rc=$?
}
docs() { jq -s length <<< "$out" 2> /dev/null; }
rewritten() { jq -s -r '.[0].hookSpecificOutput.updatedInput.command' <<< "$out" 2> /dev/null; }

run 'git status'
check "git status: one document" "$(docs)" "1"
check "git status becomes rtk git status" "$(rewritten)" "rtk git status"
check "git status: allow" "$(jq -r '.hookSpecificOutput.permissionDecision' <<< "$out")" "allow"

run $'cd /tmp && python3 - <<\'EOF\'\nprint(1)\nEOF\ngit diff --stat'
check "heredoc script then a git diff line: no output" "$out" ""
check "heredoc script then a git diff line: exit 0" "$rc" "0"

run $'git log --oneline\necho second line'
check "git log then a second line: exactly one document" "$(docs)" "1"
check "git log then a second line: the whole command is rewritten" "$(rewritten)" $'rtk git log --oneline\necho second line'

run $'echo hi\ngit status'
check "a git line that is not first: no output" "$out" ""
run $'git status\ngit diff\ngit show HEAD'
check "three git lines: one document" "$(docs)" "1"
check "three git lines: rtk goes on the start only" "$(rewritten)" $'rtk git status\ngit diff\ngit show HEAD'

run 'npm test -- --watch=false'
check "npm test keeps its args" "$(rewritten)" "rtk npm test -- --watch=false"
run 'npm run test'
check "npm run test becomes rtk npm test" "$(rewritten)" "rtk npm test"
run 'npx tsc --noEmit'
check "npx tsc becomes rtk tsc" "$(rewritten)" "rtk tsc --noEmit"
run 'tsc'
check "bare tsc becomes rtk tsc" "$(rewritten)" "rtk tsc"
run 'npx eslint src'
check "npx eslint becomes rtk lint" "$(rewritten)" "rtk lint src"
run 'cargo build --release'
check "cargo build" "$(rewritten)" "rtk cargo build --release"
run 'vitest run a.test.ts'
check "vitest run" "$(rewritten)" "rtk vitest run a.test.ts"
run 'next build'
check "next build" "$(rewritten)" "rtk next build"
run 'ls -la'
check "unrelated command: no output" "$out" ""
run 'echo "git status"'
check "quoted mention: no output" "$out" ""

# #5402: the hook's 'allow' covers the whole command line, so inside a Sindri launch it would pass a command the Step doesn't list.
run 'git status && touch marker'
check "plain session: the output is what it was" "$out" '{
  "hookSpecificOutput": {
    "hookEventName": "PreToolUse",
    "permissionDecision": "allow",
    "updatedInput": {
      "command": "rtk git status && touch marker"
    }
  }
}'
decision() { jq -r '.hookSpecificOutput.permissionDecision // "none"' <<< "$out" 2> /dev/null; }
AW_SINDRI_LAUNCH="" run 'git status'
check "an empty AW_SINDRI_LAUNCH is a plain session" "$(decision)" "allow"
export AW_SINDRI_LAUNCH=LCH-00000000000000000000000000000001
for c in 'git status' 'git status && touch marker' 'git log | sh' 'git push origin HEAD' 'npm test' 'npx tsc' 'cargo build'; do
  run "$c"
  check "Sindri launch: '$c' gets no permission decision" "$(decision)" "none"
  check "Sindri launch: '$c' is still rewritten, as one document" "$(docs):$(rewritten | cut -c1-4)" "1:rtk "
done
run 'npm run test -- --x'
check "Sindri launch: the rewrite is the same one" "$(rewritten)" "rtk npm test -- --x"
# 'rtk lint <name>' runs any program of that name, so a Step never lists it: its eslint stays as typed.
for c in 'eslint' 'eslint src' 'npx eslint --fix a.js'; do
  run "$c"
  check "Sindri launch: '$c' is left alone" "$rc:$out" "0:"
done
run 'ls -la'
check "Sindri launch: unrelated command: no output" "$out" ""
unset AW_SINDRI_LAUNCH

# #4308: a command over 128 KiB is still rewritten. As one jq argv string the encoder failed exec and printed nothing.
head -c 204800 /dev/zero | tr '\0' x > "$WORK/big.txt"
{ printf 'git log --grep '; cat "$WORK/big.txt"; } > "$WORK/big-cmd.txt"
out="$(jq -nc --rawfile c "$WORK/big-cmd.txt" '{tool_name:"Bash",tool_input:{command:$c}}' | PATH="$WORK/bin:$PATH" bash "$HOOK" 2> /dev/null)"; rc=$?
check "200 KB git log: exit 0" "$rc" "0"
check "200 KB git log: one document, the whole command rewritten" "$(docs):$(rewritten | wc -c | tr -d ' ')" "1:204820"

[ "$fail" = 0 ] && echo "all passed" || exit 1
