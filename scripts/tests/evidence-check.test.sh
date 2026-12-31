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
d="$T/onegone" && mkdir -p "$d" && printf '%s' "$good" | jq '.artifacts += ["02-missing.png"]' > "$d/pack.json"
printf 'png' > "$d/01-orders-desktop.png"
expect "one present and one missing artifact" \
  "$(bash "$SEL" check --dir "$d" --head "$HEAD" --base "$BASE" | sed -n 's/^reasons=//p')" "missing-attachment"
# 1000 artifacts check in linear time: the old lookup took about 28 s here.
d="$T/many" && mkdir -p "$d"
i=0; while [ "$i" -lt 1000 ]; do printf 'x' > "$d/a$i.png"; i=$((i + 1)); done
printf '%s' "$good" | jq '.artifacts = [range(1000) | "a\(.).png"]' > "$d/pack.json"
t0=$(date +%s)
many="$(bash "$SEL" check --dir "$d" --head "$HEAD" --base "$BASE" | sed -n 's/^state=//p')"
t1=$(date +%s)
expect "1000 artifacts pass" "$many" "ok"
if [ $((t1 - t0)) -le 5 ]; then ok "1000 artifacts in $((t1 - t0)) s"; else bad "1000 artifacts took $((t1 - t0)) s, want 5 or less"; fi
expect "an attachment outside the folder" "$(run escape '.artifacts = ["../good/pack.json"]')" "1 missing-attachment"

# Regression suites the application declares: missing, failed or run at another head.
expect "a required suite that never ran" "$(run nosuite . --require-suite api-save --require-suite flags-off)" \
  "1 suite-missing"
expect "a required suite that failed" "$(run sfail '.regression[0].status = "FAIL"' --require-suite api-save)" "1 suite-failed"
expect "a required suite run at another head" \
  "$(run sstale ".regression[0].head = \"$OLD\"" --require-suite api-save)" "1 suite-stale"

expect "a required suite row with no head" "$(run snohead 'del(.regression[0].head)' --require-suite api-save)" "1 suite-no-head"

# No evidence files at all: an empty artifacts list with no raw cross-check output proves nothing. Raw output counts.
expect "no artifacts and no raw output" "$(run noart '.artifacts = []')" "1 no-artifacts"
d="$T/raw" && mkdir -p "$d"
printf '%s' "$good" | jq '.artifacts = [] | .cross_checks = [{claim: "row saved", raw_output_file: "save.txt", status: "PASS"}]' > "$d/pack.json"
printf 'ok\n' > "$d/save.txt"
expect "raw cross-check output is evidence" "$(bash "$SEL" check --dir "$d" --head "$HEAD" --base "$BASE"; echo "rc=$?")" "$(printf 'state=ok\nreasons=\ndir=%s\nrc=0' "$d")"
rm "$d/save.txt"
expect "a raw output file that is missing" "$(bash "$SEL" check --dir "$d" --head "$HEAD" | sed -n 's/^reasons=//p')" "missing-attachment"

# The application's regression kinds (card 06, TP-19 to TP-21) are tests the application writes. check enforces that the
# pack carries a PASS row of each kind the review requires, at this head, run through the shipped entry point.
kinds='.regression = [
  {suite: "save", kinds: ["persisted-save"], entry: "route", head: $h, status: "PASS"},
  {suite: "writes", kinds: ["partial-write", "flag-off", "compat-new-client-old-server"], entry: "route", head: $h, status: "PASS"},
  {suite: "client", kinds: ["compat-old-client-new-server", "cancel"], entry: "route", head: $h, status: "PASS"},
  {suite: "queries", kinds: ["query-count"], entry: "route", head: $h, status: "PASS", counts: {"1": 4, "100": 4}}]'
krun() { # name, extra jq edit, required kinds...
  local name="$1" edit="$2"; shift 2
  local d="$T/$name" args=() k
  mkdir -p "$d"
  printf '%s' "$good" | jq --arg h "$HEAD" "$kinds | $edit" > "$d/pack.json"
  printf 'png' > "$d/01-orders-desktop.png"
  for k in "$@"; do args+=(--require-kind "$k"); done
  local rc=0 out
  out="$(bash "$SEL" check --dir "$d" --head "$HEAD" --base "$BASE" "${args[@]}" 2>&1)" || rc=$?
  printf '%s %s\n' "$rc" "$(printf '%s\n' "$out" | sed -n 's/^reasons=//p')"
}
ALL="persisted-save partial-write flag-off compat-new-client-old-server compat-old-client-new-server cancel query-count"
expect "every kind present passes" "$(krun allkinds . $ALL)" "0 "
for k in $ALL; do
  expect "TP-19..21: missing $k holds" \
    "$(krun "drop-$k" "(.regression[] | .kinds) |= map(select(. != \"$k\"))" $ALL)" "1 kind-missing-$k"
done
expect "TP-21: a kind proven only through a helper" "$(krun helper '.regression[0].entry = "helper"' persisted-save)" \
  "1 kind-helper-only-persisted-save"
expect "a kind row with no entry is helper-only" "$(krun noentry 'del(.regression[0].entry)' persisted-save)" \
  "1 kind-helper-only-persisted-save"
expect "a failed kind row" "$(krun kfail '.regression[0].status = "FAIL"' persisted-save)" "1 kind-failed-persisted-save"
expect "a kind row from another head" "$(krun kstale ".regression[0].head = \"$OLD\"" persisted-save)" "1 kind-stale-persisted-save"
expect "a PASS and a FAIL row of one kind at this head" \
  "$(krun mixed '.regression += [{suite: "save2", kinds: ["persisted-save"], entry: "route", head: $h, status: "FAIL"}]' persisted-save)" \
  "1 kind-failed-persisted-save"
oldfail='.regression += [{suite: "save2", kinds: ["persisted-save"], entry: "route", head: "'"$OLD"'", status: "FAIL"}]'
expect "an old FAIL row beside a current PASS row passes" "$(krun oldfail "$oldfail" persisted-save)" "0 "
expect "query counts that are text" "$(krun ctext '.regression[3].counts = {"1": "x", "100": "x"}' query-count)" "1 query-count-grows"
expect "query counts that are null" "$(krun cnull '.regression[3].counts = {"1": null, "100": null}' query-count)" "1 query-count-grows"
expect "TP-21: queries that grow with the rows" "$(krun grow '.regression[3].counts = {"1": 4, "100": 103}' query-count)" \
  "1 query-count-grows"
expect "TP-21: query counts missing" "$(krun nocount 'del(.regression[3].counts)' query-count)" "1 query-count-grows"
# TP-16 (card 05, owned here): the application's mutation run removes the guard and the public-entry test must fail.
expect "TP-16: no guard-removed run holds" "$(krun noguard . guard-removed)" "1 kind-missing-guard-removed"
expect "TP-16: a guard-removed run through the route passes" \
  "$(krun guard '.regression += [{suite: "mutate", kinds: ["guard-removed"], entry: "route", head: $h, status: "PASS"}]' guard-removed)" "0 "
expect "TP-16: a guard-removed run through a helper holds" \
  "$(krun guardh '.regression += [{suite: "mutate", kinds: ["guard-removed"], entry: "helper", head: $h, status: "PASS"}]' guard-removed)" \
  "1 kind-helper-only-guard-removed"
expect "an unrequired kind may be absent" "$(krun onekind '.regression = .regression[0:1]' persisted-save)" "0 "
bash "$SEL" check --dir "$T/good" --head "$HEAD" --require-kind > /dev/null 2>&1
expect "an empty --require-kind is usage" "$?" "2"
grep -q 'require-kind' "$ROOT/skills/review/SKILL.md" && ok "review passes the required kinds" || bad "review never passes --require-kind"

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

# Stacked PRs: stamp records the merge base with the PR's own base branch, the base /review computes (prepare-diff.sh),
# so a pack made on a branch stacked on another branch checks ok, and one made against the default branch holds.
S="$T/stack" && mkdir -p "$S" && git -C "$S" init -q -b main
sg() { git -C "$S" -c user.name=t -c user.email=t@example.invalid "$@"; }
printf '1\n' > "$S/f" && sg add f && sg commit -q -m m1
sg checkout -q -b featA && printf 'a\n' > "$S/a" && sg add a && sg commit -q -m a1
sg checkout -q -b featB && printf 'b\n' > "$S/b" && sg add b && sg commit -q -m b1
sg checkout -q main && printf '2\n' >> "$S/f" && sg commit -q -am m2 && sg checkout -q featB
sg update-ref refs/remotes/origin/HEAD main && sg update-ref refs/remotes/origin/featA featA
GB="$T/stack-bin" && mkdir -p "$GB"
cat > "$GB/gh" <<'SH'
#!/bin/bash
# gh pr view: the base branch name when asked for baseRefName, else the PR number.
case "$*" in *baseRefName*) printf 'featA\n' ;; *) printf '12\n' ;; esac
SH
chmod +x "$GB/gh"
stamped="$(PATH="$GB:$PATH" bash "$SEL" stamp --cwd "$S")"
want_base="$(git -C "$S" merge-base origin/featA HEAD)"
main_base="$(git -C "$S" merge-base origin/HEAD HEAD)"
expect "stamp records the merge base with the PR's base branch" "$(printf '%s' "$stamped" | jq -r .base)" "$want_base"
sh_head="$(git -C "$S" rev-parse HEAD)"
d="$T/stacked" && mkdir -p "$d" && printf 'png' > "$d/01-orders-desktop.png"
printf '%s' "$good" | jq --argjson st "$stamped" '.head = $st.head | .base = $st.base | .regression = []' > "$d/pack.json"
expect "a stacked pack checks ok against review's base" \
  "$(bash "$SEL" check --dir "$d" --head "$sh_head" --base "$want_base" | sed -n 's/^state=//p')" "ok"
printf '%s' "$good" | jq --arg h "$sh_head" --arg b "$main_base" '.head = $h | .base = $b | .regression = []' > "$d/pack.json"
expect "a pack made against the default branch holds for a stacked PR" \
  "$(bash "$SEL" check --dir "$d" --head "$sh_head" --base "$want_base" | sed -n 's/^reasons=//p')" "stale-base"
grep -q 'merge-base origin/HEAD HEAD' "$ROOT/skills/verify-app/references/web.md" && bad "verify-app web sub-guide still computes the base itself" ||
  ok "verify-app web sub-guide takes the base from stamp"

# The consumers run check after pick, and verify-app records what check reads.
grep -q 'evidence-select.sh" check' "$ROOT/skills/review/SKILL.md" && ok "review runs check" || bad "review does not run check"
grep -q '"preconditions"' "$ROOT/skills/_shared/evidence-pack.md" && ok "evidence-pack.md documents preconditions" ||
  bad "evidence-pack.md does not document preconditions"
grep -q 'preconditions' "$ROOT/skills/verify-app/references/web.md" && ok "verify-app web sub-guide records preconditions" ||
  bad "verify-app web sub-guide does not record preconditions"

echo "evidence-check: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
