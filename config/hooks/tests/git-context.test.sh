#!/usr/bin/env bash
# aw-hook's git-context prints one line that points at the repo's command catalog and counts its entries. It prints no such line for
# a missing catalog, a catalog that isn't JSON or a folder outside git, and always exits 0.
# Run: AW_HOOK_BIN=<aw-hook> bash config/hooks/tests/run-native.sh config/hooks/tests/git-context.test.sh
set -uo pipefail
HOOK="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/git-context.sh"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
for r in with without broken; do mkdir -p "$WORK/$r/.agentic-workflow"; git -C "$WORK/$r" init -q; done
mkdir "$WORK/plain"
echo '{"schema":1,"entries":[{"id":"a"},{"id":"b"},{"id":"c"}]}' > "$WORK/with/.agentic-workflow/commands.json"
echo 'not json' > "$WORK/broken/.agentic-workflow/commands.json"
line() { (cd "$WORK/$1" && bash "$HOOK" < /dev/null; echo "rc=$?") | grep -E '^(Commands: |rc=)'; }
check "a catalog: one pointer line with the count" "$(line with)" \
  $'Commands: 3 in .agentic-workflow/commands.json; find one with: aw-commands search <words>\nrc=0'
for r in without broken plain; do check "$r: no pointer" "$(line "$r")" "rc=0"; done
exit "$fail"
