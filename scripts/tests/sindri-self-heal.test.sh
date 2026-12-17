#!/usr/bin/env bash
# Tests for scripts/sindri-self-heal.sh (Boards spec PR 9 item 3, TP-24). Run: bash scripts/tests/sindri-self-heal.test.sh
# No real sindri: a stub on PATH plays the control plane from files in its own folder and logs every call, the
# AW_SINDRI_SELF_HEAL_DEPTH it saw, and what `self-heal draft` got on standard input.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"
HEAL="$ROOT/scripts/sindri-self-heal.sh"
fail=0

check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
contains() { # $1 name, $2 haystack, $3 needle
  case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  missing: $3"; echo "  in:      $2"; fail=1 ;; esac
}
lacks() { # $1 name, $2 haystack, $3 needle
  case "$2" in *"$3"*) echo "not ok - $1"; echo "  unexpected: $3"; echo "  in:         $2"; fail=1 ;; *) echo "ok - $1" ;; esac
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/bin"
cat >"$WORK/bin/sindri" <<'STUB'
#!/usr/bin/env bash
# The stub control plane. $STUB holds: up (running), status.json, headless (ok|fail|refuse), rebuild (ok|fail),
# repo-status.json, onboard (ok|fail). Every call goes to $STUB/calls with the depth it saw.
printf '%s depth=%s\n' "$*" "${AW_SINDRI_SELF_HEAL_DEPTH:-unset}" >>"$STUB/calls"
healthy='{"views":{"stalled":false,"stalledAt":null},"health":{"word":"healthy","problems":[],"sentence":null}}'
case "$*" in
  "status --json")
    if [ -e "$STUB/up" ]; then cat "$STUB/status.json"; exit 0; fi
    echo "SND-CLI-002 not running: no control plane at 127.0.0.1:7410 (fix: sindri)" >&2; exit 1 ;;
  "--headless")
    case "$(cat "$STUB/headless" 2>/dev/null)" in
      ok) touch "$STUB/up"; echo "Sindri is running"; exit 0 ;;
      refuse) echo "SND-AUTH-002 refused: an agent session may not start the control plane" >&2; exit 2 ;;
      *) echo "SND-CLI-004 the control plane did not come up in 30s" >&2; exit 1 ;;
    esac ;;
  "views rebuild")
    if [ "$(cat "$STUB/rebuild" 2>/dev/null)" = ok ]; then printf '%s' "$healthy" >"$STUB/status.json"; echo "rebuilt to 9"; exit 0; fi
    echo "SND-VIEW-003 rebuild failed at 7" >&2; exit 1 ;;
  "repo status "*" --json") cat "$STUB/repo-status.json"; exit 1 ;;
  "repo onboard "*)
    if [ "$(cat "$STUB/onboard" 2>/dev/null)" = ok ]; then echo '{"state":"onboarded","path":"/r","name":"demo"}' >"$STUB/repo-status.json"; exit 0; fi
    echo "SND-SETUP-007 onboarding failed" >&2; exit 1 ;;
  "self-heal draft")
    cat >"$STUB/draft"
    if grep -q 'SND-AUTH-002' "$STUB/draft"; then echo "no draft: SND-AUTH-002 is an expected refusal, not a fault"; else echo "draft written: /state/self-heal/drafts/abc.md"; fi
    exit 0 ;;
  *) exit 0 ;;   # restart, mcp register and the rest: logged, so a test can see they never ran
esac
STUB
chmod +x "$WORK/bin/sindri"

HEALTHY='{"views":{"stalled":false,"stalledAt":null},"health":{"word":"healthy","problems":[],"sentence":null}}'
# shellcheck disable=SC2016  # the backticks are text in the JSON
STALLED='{"views":{"stalled":true,"stalledAt":7,"stalledType":"item.created"},"health":{"word":"stalled","problems":[{"code":"SND-VIEW-001","text":"Views are stalled at 7: run `sindri views rebuild`","clause":"the views stopped at event 7"}]}}'
STALE_BUILD='{"views":{"stalled":false,"stalledAt":null},"health":{"word":"degraded","problems":[{"code":"SND-BUILD-001","text":"The running build is not the installed one: sindri restart","clause":"the running build is not the installed one"}]}}'

n=0
# fresh: a new stub folder and state dir; sets STUB and STATE.
fresh() {
  n=$((n + 1))
  STUB="$WORK/stub$n"; STATE="$WORK/state$n"
  mkdir -p "$STUB" "$STATE"
  : >"$STUB/calls"; touch "$STUB/up"
  printf '%s' "$HEALTHY" >"$STUB/status.json"
  echo '{"state":"outside-git","path":null,"name":null}' >"$STUB/repo-status.json"
}
# run [args...]: runs the script on the stub; sets OUT (stdout+stderr) and RC.
run() {
  OUT="$(env -u AW_SINDRI_SELF_HEAL_DEPTH -u AW_SINDRI_DISABLE PATH="$WORK/bin:$PATH" STUB="$STUB" AW_STATE_DIR="$STATE" HOME="$WORK" bash "$HEAL" "$@" 2>&1)"
  RC=$?
}
calls() { cat "$STUB/calls"; }
count() { grep -c -x -e "$1 depth=1" "$STUB/calls"; }

# --- guards ---
fresh
OUT="$(PATH="$WORK/bin:$PATH" STUB="$STUB" AW_STATE_DIR="$STATE" AW_SINDRI_DISABLE=1 bash "$HEAL" 2>&1)"; RC=$?
check "AW_SINDRI_DISABLE=1 exits 0" "$RC" "0"
check "AW_SINDRI_DISABLE=1 prints one line" "$(printf '%s\n' "$OUT" | wc -l | tr -d ' ')" "1"
check "AW_SINDRI_DISABLE=1 calls nothing" "$(calls)" ""

fresh
OUT="$(PATH="$WORK/bin:$PATH" STUB="$STUB" AW_STATE_DIR="$STATE" AW_SINDRI_SELF_HEAL_DEPTH=1 bash "$HEAL" 2>&1)"; RC=$?
check "depth 1 is refused with exit 3" "$RC" "3"
contains "depth refusal says why" "$OUT" "AW_SINDRI_SELF_HEAL_DEPTH=1"
check "depth refusal calls nothing" "$(calls)" ""

fresh
run
check "healthy: exit 0" "$RC" "0"
check "healthy: only reads status" "$(calls)" "status --json depth=1"
check "healthy: the lock holds this run's time" "$(head -n 1 "$STATE/self-heal.lock" | grep -c '^[0-9][0-9]*$')" "1"
: >"$STUB/calls"
run
check "a second run within 5 minutes exits 3" "$RC" "3"
contains "the lock refusal says when to try again" "$OUT" "the last self-heal ran"
check "the lock refusal calls nothing" "$(calls)" ""

fresh
echo "$(( $(date +%s) - 301 ))" >"$STATE/self-heal.lock"
run
check "a lock older than 5 minutes is taken over" "$RC" "0"

fresh
echo "garbage" >"$STATE/self-heal.lock"
run
check "a lock with no time in it is taken over" "$RC" "0"

# --- Tier 1 ---
fresh
rm -f "$STUB/up"; echo ok >"$STUB/headless"
run
check "down: started with sindri --headless, exit 0" "$RC" "0"
check "down: --headless ran once" "$(count "--headless")" "1"
check "every child saw AW_SINDRI_SELF_HEAL_DEPTH=1" "$(grep -vc ' depth=1$' "$STUB/calls")" "0"

fresh
rm -f "$STUB/up"; echo fail >"$STUB/headless"
run
check "down and --headless keeps failing: exit 1" "$RC" "1"
check "down: at most 3 tries" "$(count "--headless")" "3"
contains "the draft names the command and its tries" "$(cat "$STUB/draft")" "self-heal tried: sindri --headless (3 tries, last exit 1)"
contains "the draft carries the command's error" "$(cat "$STUB/draft")" "SND-CLI-004"
contains "the script says where the draft went" "$OUT" "draft written: /state/self-heal/drafts/abc.md"

fresh
rm -f "$STUB/up"; echo refuse >"$STUB/headless"
run
check "an expected refusal: still exit 1" "$RC" "1"
contains "an expected refusal: no draft" "$OUT" "no draft: SND-AUTH-002 is an expected refusal"

fresh
printf '%s' "$STALLED" >"$STUB/status.json"; echo ok >"$STUB/rebuild"
run
check "stalled views: sindri views rebuild, exit 0" "$RC" "0"
check "stalled views: one rebuild" "$(count "views rebuild")" "1"

fresh
printf '%s' "$STALLED" >"$STUB/status.json"; echo fail >"$STUB/rebuild"
run
check "a rebuild that keeps failing: exit 1" "$RC" "1"
check "a rebuild that keeps failing: 3 tries" "$(count "views rebuild")" "3"
contains "the draft holds the health problem" "$(cat "$STUB/draft")" "SND-VIEW-001 Views are stalled at 7"

fresh
printf '%s' '{"views":{"stalled":true,"stalledAt":null,"stalledType":"SND-LEDGER-002: locked"},"health":{"word":"stalled","problems":[{"code":"SND-LEDGER-002","text":"The ledger cannot be read: run sindri doctor"}]}}' >"$STUB/status.json"
run
check "a ledger that can't be read is not a rebuild: exit 1" "$RC" "1"
check "a ledger that can't be read: no rebuild" "$(count "views rebuild")" "0"

fresh
echo '{"state":"not-onboarded","path":"/r","name":"demo"}' >"$STUB/repo-status.json"; echo ok >"$STUB/onboard"
run --repo /r
check "a profiled repo not onboarded: onboarded, exit 0" "$RC" "0"
check "a profiled repo: sindri repo onboard /r ran once" "$(count "repo onboard /r")" "1"

fresh
echo '{"state":"not-onboarded","path":"/x","name":null}' >"$STUB/repo-status.json"
run --repo /x
check "a repo the profile doesn't name: exit 0" "$RC" "0"
check "a repo the profile doesn't name: never onboarded" "$(count "repo onboard /x")" "0"

fresh
printf '%s' "$STALE_BUILD" >"$STUB/status.json"
run
check "a stale build (fix: restart) is not Tier 1: exit 1" "$RC" "1"
contains "a stale build goes to a draft" "$(cat "$STUB/draft")" "SND-BUILD-001"

# --- the allowlist ---
for words in "--headless" "views rebuild" "repo onboard /r"; do
  # shellcheck disable=SC2086
  OUT="$(bash "$HEAL" --check $words 2>&1)"; RC=$?
  check "--check allows sindri $words" "$RC" "0"
done
for words in "restart" "restart --wait" "mcp register --apply" "mcp register --apply --providers all" "views rebuild --no-start" "repo add /r" "stop"; do
  # shellcheck disable=SC2086
  OUT="$(bash "$HEAL" --check $words 2>&1)"; RC=$?
  check "--check refuses sindri $words with exit 3" "$RC" "3"
done
lacks "no run ever called sindri restart" "$(cat "$WORK"/stub*/calls)" "restart"
lacks "no run ever called sindri mcp register" "$(cat "$WORK"/stub*/calls)" "mcp"

# --- usage ---
fresh
run --bogus
check "an unknown flag is usage, exit 2" "$RC" "2"
run --repo
check "--repo without a path is usage, exit 2" "$RC" "2"
OUT="$(bash "$HEAL" --check 2>&1)"; RC=$?
check "--check without words is usage, exit 2" "$RC" "2"

exit "$fail"
