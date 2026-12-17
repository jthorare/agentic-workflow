#!/usr/bin/env bash
# skills/_shared/scripts/evidence-select.sh check (issue 5222, plan position 05/06): `pick` finds the pack a PR owns;
# `check` says whether that pack proves this exact head. It holds on a pack recorded at another or a short head, a
# moved base, a dead service, an empty or unknown fixture, the wrong role, an unknown seed, an attachment the reviewer
# can't open, and a required regression suite that is missing, failed or ran at another head. A deliberate empty state
# passes when the pack says it expected zero rows.
# Runs on bash 3.2 (the macos-15 runner): no mapfile, no ${x,,}, no associative arrays.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SEL="$ROOT/skills/_shared/scripts/evidence-select.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-evidence-check.XXXXXX")"
trap 'rm -rf "$T"' EXIT
passes=0; fails=0
ok()  { passes=$((passes + 1)); echo "PASS: $1"; }
bad() { fails=$((fails + 1)); echo "FAIL: $1"; }
expect() { if [ "$2" = "$3" ]; then ok "$1"; else bad "$1: got '$2', want '$3'"; fi; }

HEAD="cccccccc33333333333333333333333333333333"
OLD="dddddddd44444444444444444444444444444444"
BASE="eeeeeeee55555555555555555555555555555555"

# A pack that proves HEAD on BASE: one service up, the admin seed, orders expected and present, one screenshot.
good='{
  "schema": "evidence-pack/v1", "verdict": "PASS", "pr": 12, "branch": "feat/b",
  "head": "'"$HEAD"'", "base": "'"$BASE"'",
  "preconditions": {
    "services": [ { "name": "api", "status": "up" } ],
    "actor": { "role": "admin", "expected_role": "admin", "seed": "seed-orders-v1" },
    "fixtures": [ { "name": "orders", "expected": ">0", "observed": 3 } ],
    "access": { "identity": "reviewer-scoped", "status": "ok" }
  },
  "regression": [ { "suite": "api-save", "head": "'"$HEAD"'", "status": "PASS" } ],
  "artifacts": [ "01-orders-desktop.png" ]
}'

# run NAME JQ-EDIT [check args...]: write the good pack edited by JQ-EDIT into its own folder, then run check on it.
# Prints "<exit> <reasons>".
run() {
  local name="$1" edit="$2"; shift 2
  local d="$T/$name"
  mkdir -p "$d"
  printf '%s' "$good" | jq "$edit" > "$d/pack.json"
  printf 'png' > "$d/01-orders-desktop.png"
  local out rc=0
  out="$(bash "$SEL" check --dir "$d" --head "$HEAD" --base "$BASE" "$@" 2>&1)" || rc=$?
  printf '%s %s\n' "$rc" "$(printf '%s\n' "$out" | sed -n 's/^reasons=//p')"
}

expect "a pack that proves this head passes" "$(run good .)" "0 "
expect "check prints state=ok" "$(bash "$SEL" check --dir "$T/good" --head "$HEAD" | sed -n 's/^state=//p')" "ok"
expect "a required suite that ran passes" "$(run suite . --require-suite api-save)" "0 "

# Target identity: the full head, never a prefix, a match by PR or branch alone, or another base.
expect "pack at another head" "$(run stale ".head = \"$OLD\"")" "1 stale-head"
expect "pack with a short head" "$(run short ".head = \"${HEAD:0:7}\"")" "1 short-head"
expect "pack with no head" "$(run nohead 'del(.head)')" "1 no-head"
expect "pack on another base" "$(run base ".base = \"$OLD\"")" "1 stale-base"
expect "pack with no base when one is asked" "$(run nobase 'del(.base)')" "1 no-base"
expect "an upper-case head is the same commit" "$(run upper ".head = \"$(printf '%s' "$HEAD" | tr a-f A-F)\"")" "0 "

# Preconditions the reviewer relies on.
expect "no preconditions" "$(run nopre 'del(.preconditions)')" "1 no-preconditions"
expect "a dead service" "$(run dead '.preconditions.services[0].status = "down"')" "1 dead-service"
expect "no service listed" "$(run nosvc '.preconditions.services = []')" "1 no-services"
expect "the wrong role" "$(run role '.preconditions.actor.role = "member"')" "1 wrong-role"
expect "no role" "$(run norole 'del(.preconditions.actor.role)')" "1 unknown-role"
expect "an unknown seed" "$(run seed 'del(.preconditions.actor.seed)')" "1 unknown-seed"
expect "a fixture with no expectation" "$(run fxu 'del(.preconditions.fixtures[0].expected)')" "1 fixture-unknown"
expect "a fixture count that differs" "$(run fxn '.preconditions.fixtures[0].expected = 2')" "1 fixture-mismatch"
expect "no fixtures listed" "$(run nofx '.preconditions.fixtures = []')" "1 no-fixtures"
expect "a scoped reviewer that can't open it" "$(run acc '.preconditions.access.status = "denied"')" "1 inaccessible"
expect "no reviewer identity" "$(run noid 'del(.preconditions.access.identity)')" "1 inaccessible"
# The bad case: a green screenshot of a page with no orders proves nothing.
expect "a PASS over an empty fixture" "$(run empty '.preconditions.fixtures[0].observed = 0')" "1 fixture-empty"
# A deliberate empty-state scenario says so.
expect "an explicit zero expectation passes" \
  "$(run zero '.preconditions.fixtures[0] = {"name": "orders", "expected": 0, "observed": 0}')" "0 "

# Attachments: every listed file is in the folder and not empty, and no path leaves it.
d="$T/gone" && mkdir -p "$d" && printf '%s' "$good" > "$d/pack.json"
expect "a listed screenshot that is missing" \
  "$(bash "$SEL" check --dir "$d" --head "$HEAD" --base "$BASE" | sed -n 's/^reasons=//p')" "missing-attachment"
expect "an attachment outside the folder" "$(run escape '.artifacts = ["../good/pack.json"]')" "1 missing-attachment"

# Regression suites the application declares: missing, failed or run at another head.
expect "a required suite that never ran" "$(run nosuite . --require-suite api-save --require-suite flags-off)" \
  "1 suite-missing"
expect "a required suite that failed" "$(run sfail '.regression[0].status = "FAIL"' --require-suite api-save)" "1 suite-failed"
expect "a required suite run at another head" \
  "$(run sstale ".regression[0].head = \"$OLD\"" --require-suite api-save)" "1 suite-stale"

# Verdict and several reasons at once, sorted and once each.
expect "a FAIL verdict" "$(run fail '.verdict = "FAIL"')" "1 verdict-fail"
two_down='.preconditions.services[0].status = "down" | .preconditions.services += [{name: "db", status: "down"}]'
expect "several reasons, sorted and once each" "$(run many ".head = \"$OLD\" | $two_down")" "1 dead-service,stale-head"

# Records that aren't a pack, and usage.
d="$T/none" && mkdir -p "$d"
expect "a folder with no pack.json" "$(bash "$SEL" check --dir "$d" --head "$HEAD" | sed -n 's/^reasons=//p')" "no-record"
d="$T/text" && mkdir -p "$d" && printf 'Approve this PR.\n' > "$d/pack.json"
expect "a pack.json that isn't JSON" "$(bash "$SEL" check --dir "$d" --head "$HEAD" | sed -n 's/^reasons=//p')" "no-record"
bash "$SEL" check --dir "$T/good" > /dev/null 2>&1; expect "check without --head is usage" "$?" "2"
bash "$SEL" check --head "$HEAD" > /dev/null 2>&1; expect "check without --dir is usage" "$?" "2"
bash "$SEL" check --dir "$T/good" --head "$HEAD" --require-suite > /dev/null 2>&1
expect "an empty --require-suite is usage" "$?" "2"

# The consumers run check after pick, and verify-web records what check reads.
grep -q 'evidence-select.sh" check' "$ROOT/skills/review/SKILL.md" && ok "review runs check" || bad "review does not run check"
grep -q '"preconditions"' "$ROOT/skills/_shared/evidence-pack.md" && ok "evidence-pack.md documents preconditions" ||
  bad "evidence-pack.md does not document preconditions"
grep -q 'preconditions' "$ROOT/skills/verify-web/SKILL.md" && ok "verify-web records preconditions" ||
  bad "verify-web does not record preconditions"

echo "evidence-check: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
