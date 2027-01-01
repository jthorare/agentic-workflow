#!/usr/bin/env bash
# Tests for scripts/ci/ws2-verify.sh, scripts/ci/ws2-card-lock.sh and scripts/roi/ws2-metrics.sh (design af-ws2-guardrails-build, Ph0).
# Everything runs on scratch repos and a scratch AW_STATE_DIR under mktemp -d, with stub dotnet, node, sindri and gh first on PATH:
# no build, no network. Run: bash scripts/tests/ws2-harness.test.sh
set -uo pipefail
SRC="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
has() { case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  expected to hold: $3"; echo "  actual:           $2"; fail=1 ;; esac; }
WORK="$(mktemp -d)"
WORK="$(cd "$WORK" && pwd -P)"
trap 'rc=$?; find "$WORK" -delete 2> /dev/null; [ "$fail" -eq 0 ] || rc=1; exit "$rc"' EXIT
. "$SRC/scripts/lib/test-portable.sh" # touch_ago
export AW_STATE_DIR="$WORK/state" HOME="$WORK/home" STUB="$WORK/stub" PATH="$WORK/bin:$PATH"
unset AW_DIR AW_RESULT_SKILL
mkdir -p "$HOME" "$STUB" "$WORK/bin"
g() { git -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false -c init.defaultBranch=main "$@"; }
stub() { cat > "$WORK/bin/$1"; chmod +x "$WORK/bin/$1"; }

# ---------------------------------------------------------------- ws2-card-lock.sh
card_lock_part() {
LOCK="$SRC/scripts/ci/ws2-card-lock.sh"
LOCKS="$AW_STATE_DIR/ws2-board/locks"
# The run's status is the file $STUB/<run>; no file: no answer. `hang` never answers. $STUB/<run>.counts names a count file that
# goes to 2 while sindri answers: another holder's recovery, recorded at that moment.
stub sindri <<'SH'
#!/usr/bin/env bash
[ "$1 $2 $4" = "wf run-show --json" ] || exit 2
s="$(cat "$STUB/$3" 2> /dev/null)" || exit 1
[ "$s" != hang ] || exec sleep 60
[ ! -e "$STUB/$3.counts" ] || echo 2 > "$(cat "$STUB/$3.counts")"
printf '{"id":"%s","status":"%s"}\n' "$3" "$s"
SH
lock() { OUT="$(bash "$LOCK" "$@" 2> "$ERRFILE")"; RC=$?; ERR="$(cat "$ERRFILE")"; }
run_of() { jq -r .runId "$LOCKS/$1.lock/meta.json"; }
held() { [ ! -d "$LOCKS/$1.lock" ] || echo held; }
age_lock() { # card, seconds: the lock was taken that long ago
  jq -c --argjson s "$2" '.acquiredAt -= $s' "$LOCKS/$1.lock/meta.json" > "$WORK/m" && cp "$WORK/m" "$LOCKS/$1.lock/meta.json"
}

echo running > "$STUB/w@1:1"; echo running > "$STUB/w@1:2"
lock acquire c1 build 100 w@1:1
check "acquire takes a free lock" "$RC $(jq -c '[.owner, .runId, .ttl]' <<< "$OUT")" '0 ["build","w@1:1",100]'
lock acquire c1 review-address 100 w@1:2
check "a second acquire is busy after the first shell ended" "$RC $(run_of c1)" "10 w@1:1"
has "busy names the holder" "$ERR" "held by build, run w@1:1"
for s in queued running waiting some-new-word; do
  echo "$s" > "$STUB/w@1:1"; age_lock c1 100000
  lock acquire c1 build 100 w@1:2
  check "a $s run keeps the lock past its ttl" "$RC $(run_of c1)" "10 w@1:1"
done
for s in succeeded failed cancelled; do
  bash "$LOCK" force-release c1 2> /dev/null; bash "$LOCK" acquire c1 build 32400 w@1:1 > /dev/null; echo "$s" > "$STUB/w@1:1"
  lock acquire c1 build 100 w@1:2
  check "a $s run loses the lock before its ttl" "$RC $(run_of c1)" "0 w@1:2"
done
lock release c1 build w@1:1
check "release of the run before does nothing" "$RC $(run_of c1)" "0 w@1:2"
lock release c1 review-address w@1:2
check "release by another owner does nothing" "$RC $(run_of c1)" "0 w@1:2"
lock release c1 build w@1:2
check "release by owner and run removes the lock" "$RC $(ls "$LOCKS")" "0 "
lock release c1 build w@1:2
check "release without a lock is fine" "$RC" 0

lock acquire c2 build 100 gone@1:1; lock acquire c2 build 100 w@1:2
check "no answer from sindri: busy within the ttl" "$RC" 10
age_lock c2 101; lock acquire c2 build 100 w@1:2
check "no answer from sindri: taken over past the ttl" "$RC $(run_of c2)" "0 w@1:2"
lock acquire c3 build 100; age_lock c3 101; lock acquire c3 build 100
check "no run id: taken over past the ttl" "$RC" 0
lock release c3 build ""
check "a lock without a run is released with an empty run id" "$RC $(held c3)" "0 "
echo hang > "$STUB/hang@1:1"; bash "$LOCK" acquire c3 build 100 hang@1:1 > /dev/null
began=$SECONDS; lock acquire c3 build 100 w@1:2; took=$((SECONDS - began))
check "a sindri that hangs is cut off: busy within the ttl" "$RC $([ "$took" -lt 30 ] && echo cut)" "10 cut"

mkdir "$LOCKS/c4.lock"; lock acquire c4 build 100 w@1:2
check "no meta.json: busy" "$RC" 10
echo '{"owner":' > "$LOCKS/c4.lock/meta.json"; touch_ago "$LOCKS/c4.lock" "2 hours ago"; lock acquire c4 move-merge-gate 300 w@1:2
check "a broken meta.json: busy, also past the caller's ttl" "$RC" 10
touch_ago "$LOCKS/c4.lock" "10 hours ago"; lock acquire c4 build 100 w@1:2
check "a broken meta.json past the longest ttl: taken over" "$RC $(run_of c4)" "0 w@1:2"
lock force-release c4
check "force-release removes any lock" "$RC $(held c4)" "0 "

for o in "build 32400" "review-address 7800" "move-merge-gate 300"; do
  lock acquire "d-${o% *}" "${o% *}"
  check "default ttl of ${o% *}" "$(jq .ttl <<< "$OUT")" "${o#* }"
done

echo failed > "$STUB/dead@1:1"; bash "$LOCK" acquire race build 32400 dead@1:1 > /dev/null
for i in 1 2 3 4 5 6 7 8; do
  echo running > "$STUB/r@1:$i"
  (bash "$LOCK" acquire race build 100 "r@1:$i" > /dev/null 2>&1; echo $? > "$WORK/race.$i") &
done
wait
check "eight at once over a dead run: one gets the lock" "$(cat "$WORK"/race.* | sort -n | uniq -c | xargs)" "1 0 7 10"

mkdir "$LOCKS/c5.reclaim.lock"; bash -c 'echo $$' > "$LOCKS/c5.reclaim.lock/pid"
bash "$LOCK" acquire c5 build 32400 dead@1:1 > /dev/null; lock acquire c5 build 100 w@1:2
check "the reclaim mutex of a dead shell is taken over" "$RC $(run_of c5)" "0 w@1:2"
check "no reclaim folder or half removed lock is left" "$(ls "$LOCKS" | grep -E 'reclaim|gone|\.run\.')" ""

two=0
for n in 1 2 3 4 5; do
  bash "$LOCK" acquire "t$n" build 32400 dead@1:1 > /dev/null; mkdir "$LOCKS/t$n.reclaim.lock"
  bash -c 'echo $$' > "$LOCKS/t$n.reclaim.lock/pid"
  for i in 1 2 3; do (bash "$LOCK" acquire "t$n" build 100 "r@1:$i" > /dev/null 2>&1; echo $? > "$WORK/two.$i") & done
  wait
  [ "$(cat "$WORK"/two.* | grep -cx 0)" = 1 ] || two=$((two + 1))
done
check "three at once over a dead run and a dead mutex: always one gets the lock" "$two" 0

lock acquire-recovery c6 ci_failed 2 7800 w@1:2; check "round 1 may start" "$RC" 0
lock record-recovery c6; check "round 1 is counted" "$RC $OUT" "0 1"
lock release c6 ci_failed w@1:2; lock acquire-recovery c6 merge_conflict 2 7800 w@1:2; check "round 2 may start, for any owner" "$RC" 0
lock record-recovery c6; lock release c6 merge_conflict w@1:2; lock acquire-recovery c6 ci_failed 2 7800 w@1:2
check "round 3 is refused and holds no lock" "$RC $(held c6)" "20 "
echo failed > "$STUB/dead@1:2"; echo 1 > "$AW_STATE_DIR/ws2-board/attempts/c7.count"
echo "$AW_STATE_DIR/ws2-board/attempts/c7.count" > "$STUB/dead@1:2.counts"
bash "$LOCK" acquire c7 ci_failed 7800 dead@1:2 > /dev/null; lock acquire-recovery c7 ci_failed 2 7800 w@1:2
check "a round counted while the lock was taken over stops the third one" "$RC $(held c7)" "20 "
echo x > "$AW_STATE_DIR/ws2-board/attempts/c6.count"; lock acquire-recovery c6 ci_failed 2 7800 w@1:2
check "a count that can't be read is refused" "$RC $(held c6)" "1 "

A="$(printf 'a%.0s' {1..40})" B="$(printf 'b%.0s' {1..40})"
stub gh <<'SH'
#!/usr/bin/env bash
[ "$1 $2 $3 $4" = "api repos/acme/widgets/pulls/7 --jq .head.sha" ] && cat "$STUB/head"
SH
echo "$A" > "$STUB/head"
lock pr-head acme/widgets#7; check "pr-head prints the sha as JSON" "$RC $OUT" "0 {\"sha\":\"$A\"}"
lock pr-head https://github.com/acme/widgets/pull/7; check "pr-head takes a URL" "$RC $OUT" "0 {\"sha\":\"$A\"}"
lock assert-head acme/widgets#7 "$A"; check "assert-head passes on the same head" "$RC" 0
lock assert-head acme/widgets#7 "$B"; check "assert-head fails on another head" "$RC" 1
echo null > "$STUB/head"; lock pr-head acme/widgets#7; check "a head that is no sha is refused" "$RC $OUT" "1 "
lock pr-head acme/widgets#8; check "gh failing is an error" "$RC $OUT" "1 "
for bad in "acquire ../x build" "acquire c1 build 0" "acquire c1 build 10 --json" "release c1 build" "pr-head widgets" "nope" ""; do
  # shellcheck disable=SC2086
  lock $bad; check "usage: '$bad'" "$RC" 2
done
}

# ---------------------------------------------------------------- ws2-verify.sh
verify_part() {
# A bare origin at .../acme/widgets.git with main and pull requests; the trusted checkout is $R. Each stub logs its call, prints
# noise that looks like a receipt on stdout, tries fd 3, and fails when the call holds the text in $STUB/fail.
FAKE='{"sha":"ffffffffffffffffffffffffffffffffffffffff","passed":true,"failedStep":null,"log":"x"}'
cat > "$WORK/tool" <<SH
#!/usr/bin/env bash
call="\$(basename "\$0") \$*"
echo "\$(pwd -P)|\$call" >> "$STUB/calls"
echo '$FAKE'; { echo '$FAKE' >&3; } 2> /dev/null
echo noise > made-by-a-step
if [ -e "$STUB/slow" ]; then : > "$STUB/started"; exec sleep 60; fi
if [ -s "$STUB/fail" ]; then case "\$call" in *"\$(cat "$STUB/fail")"*) exit 1 ;; esac; fi
exit 0
SH
chmod +x "$WORK/tool"
cp "$WORK/tool" "$WORK/bin/dotnet"; cp "$WORK/tool" "$WORK/bin/node"; cp "$WORK/tool" "$WORK/bin/npm"
R="$WORK/repo" ORIGIN="$WORK/remotes/acme/widgets.git"
mkdir -p "$WORK/remotes/acme" "$R"/{scripts/ci,scripts/tests,src/Judge/aot-smoke}
g init -q --bare "$ORIGIN"; g -C "$R" init -q; g -C "$R" remote add origin "$ORIGIN"
cp "$SRC/scripts/ci/ws2-verify.sh" "$R/scripts/ci/"
echo '{"parts":[{"name":"gate-checks","run":"bash scripts/sync-rules.sh --check && node scripts/check-rules.mjs && ./setup.sh --dry-run"}]}' > "$R/scripts/ci/full-run.json"
printf '#!/usr/bin/env bash\ncase "$1" in --*) shift ;; esac\nexec "$@"\n' > "$R/scripts/heavy.sh"
for s in scripts/dotnet-verify-packages.sh scripts/sync-rules.sh scripts/tests/check-deps.test.sh src/Judge/aot-smoke/run.sh setup.sh; do cp "$WORK/tool" "$R/$s"; done
g -C "$R" add -A; g -C "$R" commit -qm main; g -C "$R" push -q origin HEAD:main
pull() { # number, file: a pull request that adds the file
  g -C "$R" checkout -q --detach main; mkdir -p "$R/$(dirname "$2")"; echo x > "$R/$2"
  g -C "$R" add -A; g -C "$R" commit -qm "pr $1"; g -C "$R" push -q origin "HEAD:refs/pull/$1/head"
  g -C "$R" rev-parse HEAD; g -C "$R" checkout -q main
}
SHA7="$(pull 7 docs/a.md)" SHA8="$(pull 8 src/Judge/b.cs)" SHA9="$(pull 9 tests/Aw.Generators.Tests/c.cs)"
verify() { : > "$STUB/calls"; OUT="$(bash "$R/scripts/ci/ws2-verify.sh" --pr "$@" 2> "$ERRFILE")"; RC=$?; ERR="$(cat "$ERRFILE")"; }
trees() { ls -d "$AW_STATE_DIR"/ws2-board/verify-* 2> /dev/null; }
snapshot() { g -C "$R" status --porcelain; g -C "$R" rev-parse HEAD; g -C "$R" for-each-ref; g -C "$R" worktree list; }

echo mine > "$R/uncommitted"
before="$(snapshot)"
verify acme/widgets#7
check "a clean pull request passes" "$RC $(jq -c 'del(.log)' <<< "$OUT")" "0 {\"sha\":\"$SHA7\",\"passed\":true,\"failedStep\":null}"
check "stdout is one line" "$(wc -l <<< "$OUT" | tr -d ' ')" 1
has "what the steps print is on stderr" "$ERR" "$FAKE"
has "what the steps print is in the log" "$(cat "$(jq -r .log <<< "$OUT")")" "$FAKE"
check "the caller's checkout, refs and worktree list are as before" "$(snapshot)" "$before"
check "the worktree is gone" "$(trees)" ""
check "every step ran in a worktree of the state folder" "$(cut -d'|' -f1 "$STUB/calls" | sort -u | sed 's/-[0-9]*$//')" "$AW_STATE_DIR/ws2-board/verify-7"
check "the steps, in order" "$(cut -d'|' -f2 "$STUB/calls" | sed 's/ $//')" "dotnet build AgenticWorkflow.slnx -warnaserror -p:RestoreLockedMode=true
dotnet format AgenticWorkflow.slnx --verify-no-changes --no-restore
dotnet-verify-packages.sh
npm ci --prefix scripts --ignore-scripts --no-audit --no-fund
sync-rules.sh --check
node scripts/check-rules.mjs
setup.sh --dry-run
dotnet test --no-build --project tests/Aw.Architecture.Tests --filter-not-trait Lane=heavy
dotnet test --no-build --project tests/Aw.Sindri.Ui.Tests --filter-class *.GoldenContractTests
dotnet test --no-build --project tests/Aw.CodeIndex.Tests --filter-not-trait Lane=heavy
dotnet test --no-build --project tests/Aw.Judge.Tests --filter-not-trait Lane=heavy
node scripts/tests/scaffold.unit.mjs
node scripts/tests/check-deps.unit.mjs
check-deps.test.sh"
verify acme/widgets#8
check "a change under src/Judge adds the judge smoke test" "$RC $(jq -r .sha <<< "$OUT") $(tail -1 "$STUB/calls" | cut -d'|' -f2)" "0 $SHA8 run.sh "
verify acme/widgets#9
check "the generators suite runs when it exists" "$RC $(jq -r .sha <<< "$OUT") $(grep -c 'tests/Aw.Generators.Tests' "$STUB/calls")" "0 $SHA9 1"

for f in "dotnet build|build|1" "check-rules.mjs|check-rules|6" "setup.sh|setup|7" "Aw.Judge.Tests|judge-tests|11"; do
  IFS='|' read -r text name calls <<< "$f"
  echo "$text" > "$STUB/fail"; verify acme/widgets#7
  check "a failing $name ends the run" "$RC $(jq -c '[.sha, .passed, .failedStep]' <<< "$OUT") $(wc -l < "$STUB/calls" | tr -d ' ')" "1 [\"$SHA7\",false,\"$name\"] $calls"
done
: > "$STUB/fail"
check "a failed run leaves no worktree" "$(trees)" ""
verify acme/widgets#99
check "a pull request that can't be fetched" "$RC $(jq -c '[.sha, .passed, .failedStep]' <<< "$OUT") $(cat "$STUB/calls")" '2 [null,false,"fetch"] '
verify acme/other#7
check "a pull request of another repo" "$RC $(jq -c '[.sha, .passed, .failedStep]' <<< "$OUT")" '2 [null,false,"fetch"]'
verify https://github.com/acme/widgets/pull/7
check "a URL names the same pull request" "$RC $(jq -r .sha <<< "$OUT")" "0 $SHA7"
verify acme/widgets#7 --time-limit 0; check "usage: a time limit of 0" "$RC $OUT" "2 "
verify "acme/widgets#7;x"; check "usage: not a pull request" "$RC $OUT" "2 "

: > "$STUB/slow"
bash "$R/scripts/ci/ws2-verify.sh" --pr acme/widgets#7 > "$WORK/out" 2> /dev/null &
pid=$!
for _ in $(seq 100); do [ ! -e "$STUB/started" ] || break; sleep 0.1; done
kill -TERM "$pid"; wait "$pid"; RC=$?
check "TERM ends the step, removes the worktree and prints no receipt" "$RC $(trees)$(cat "$WORK/out")" "143 "
verify acme/widgets#7 --time-limit 3
check "at the time limit the receipt names the step" "$RC $(jq -c '[.sha, .passed, .failedStep]' <<< "$OUT") $(trees)" "1 [\"$SHA7\",false,\"build (time limit)\"] "
rm "$STUB/slow"
check "no timer outlives its run" "$(pgrep -f 'USR1 => shift 3 [0-9]')" ""
dead="$(bash -c 'echo $$')"; g -C "$R" worktree add -q --detach "$AW_STATE_DIR/ws2-board/verify-5-$dead" main
g -C "$R" update-ref "refs/ws2-verify/5-$dead/head" main
verify acme/widgets#7
check "the worktree and refs of a killed run are removed by the next run" "$RC $(trees)$(g -C "$R" for-each-ref refs/ws2-verify)" "0 "
check "the real full-run.json has the gate checks that CI runs" \
  "$(jq -r '.parts[] | select(.name == "gate-checks").run' "$SRC/scripts/ci/full-run.json" | grep -oE 'check-(env-example|deps|rules|tool-examples)|sync-rules' | sort | xargs)" \
  "check-deps check-env-example check-rules check-tool-examples sync-rules"
}

# ---------------------------------------------------------------- ws2-metrics.sh
metrics_part() {
M="$WORK/metrics" F="$WORK/roi/metrics.jsonl"
UI=tests/Aw.Sindri.Ui.Tests/Api RULES=tests/Aw.Architecture.Tests/Rules WF=src/Sindri/Aw.Sindri.Workflows
WIRE=src/CodeIndex/Aw.CodeIndex.Infrastructure/Embedding HOST=src/Sindri/Aw.Sindri.Host
for d in scripts/roi skills/_shared src/A "$UI" "$RULES" "$WF" "$WIRE" "$HOST"; do mkdir -p "$M/$d"; done
cp "$SRC/scripts/roi/ws2-metrics.sh" "$M/scripts/roi/"; cp "$SRC/skills/_shared/repo-slug.sh" "$M/skills/_shared/"
long="$(printf 'x%.0s' {1..170})"
echo "$long" > "$M/src/A/AJsonContext.cs"; echo "// $long" > "$M/src/A/BErrors.cs"; echo "$long" > "$M/src/A/Other.cs"
echo x > "$M/src/A/PublicAPI.Unshipped.txt"; echo x > "$M/$RULES/WorkflowSchedulerRules.cs"
echo x > "$M/$WF/GraphAgentLoop.Wait.cs"; echo x > "$M/$WF/GraphWorkflow.cs"; echo x > "$M/$WIRE/OllamaWire.cs"; echo x > "$M/$WIRE/ModelPin.cs"
echo '    <PackageReference Include="SkiaSharp.NativeAssets.macOS" />' > "$M/$HOST/Aw.Sindri.Host.csproj"; echo '{}' > "$M/$HOST/packages.lock.json"
cat > "$M/$UI/GoldenContractTests.cs" <<'CS'
    private static readonly Dictionary<string, X> _read = new()
    {
        ["home"] = As<Home>,
        ["items"] = As<Items>,
        ["both"] = As<Both>,
    };
    private static readonly Dictionary<(string, string), X> _readByScenario = new()
    {
        [("slug", "archived")] = As<A>,
        [("slug", "archived")] = As<B>,
    };
    private static readonly HashSet<string> _notRead = new()
    {
        "stop",   // not "home"
        "items", "both",
    };
CS
g -C "$M" init -q; g -C "$M" add -A; g -C "$M" commit -qm one
metrics() { OUT="$(bash "$M/scripts/roi/ws2-metrics.sh" "$@" 2> "$ERRFILE")"; RC=$?; ERR="$(cat "$ERRFILE")"; }

metrics --report "$F"
check "a report without a file shows the five baselines" "$RC $(grep -c baseline <<< "$OUT")" "0 5"
has "a report without a file says that it is collecting" "$OUT" "collecting trend — need at least 2 weekly points"
metrics --append "$F"
check "append writes the five numbers" "$RC $(jq -r '"\(.metric)=\(.value)/\(.source)"' "$F" | xargs)" \
  "0 publicapi_churn_30d=1/git-log registry_files_over_160=1/file-scan guardrail_blind_spots=3/file-scan di_json_commits_60d=1/git-log duplicate_wire_skia=2/file-scan"
metrics --append "$F"; metrics --report "$F"
has "two appends in one week are one point" "$OUT" "collecting trend"
ago() { date -d "$1 days ago" +%F 2> /dev/null || date -v-"$1"d +%F; }
for p in "20 14" "77 120"; do
  printf '{"metric":"guardrail_blind_spots","value":%s,"at":"%s","source":"file-scan"}\n' "${p% *}" "$(ago "${p#* }")" >> "$F"
done
metrics --report "$F"
has "two weeks show the trend, oldest first and none past 90 days" "$OUT" "by week: 20 → 3"
check "two weeks: no collecting line" "$(grep -c collecting <<< "$OUT")" 0
echo junk >> "$F"; metrics --report "$F"; check "a broken line is an error" "$RC" 2; has "it names the file" "$ERR" "$F"
AW_DIR="$WORK/aw" metrics --append
check "the default file is under AW_DIR" "$RC $(wc -l < "$WORK/aw/roi/af-ws2-guardrails-build/metrics.jsonl" | tr -d ' ')" "0 5"
mv "$M/src/A/BErrors.cs" "$WORK/b"; metrics --append "$WORK/none.jsonl"
check "a tracked file that can't be read: exit 2 and nothing written" "$RC $(ls "$WORK/none.jsonl" 2> /dev/null)" "2 "; mv "$WORK/b" "$M/src/A/BErrors.cs"
rm "$M/$HOST/packages.lock.json"; metrics --append "$WORK/none.jsonl"
check "a missing lock file: exit 2 and nothing written" "$RC $(ls "$WORK/none.jsonl" 2> /dev/null)" "2 "
has "the missing path is named" "$ERR" "$M/$HOST/packages.lock.json"
mv "$M/.git" "$WORK/no-git"; metrics --append "$WORK/none.jsonl"
check "no git repository: exit 2" "$RC" 2; has "its path is named" "$ERR" "$M/.git"
metrics; check "usage" "$RC" 2
}

# The three parts share nothing but the stubs folder, so they run side by side. Each one's last line proves that it got to its end.
parts="card_lock_part verify_part metrics_part"
for part in $parts; do
  (ERRFILE="$WORK/$part.err"; "$part"; echo "end of $part") > "$WORK/$part.out" 2>&1 &
done
wait
for part in $parts; do
  cat "$WORK/$part.out"
  ! grep -q '^not ok' "$WORK/$part.out" && [ "$(tail -1 "$WORK/$part.out")" = "end of $part" ] || fail=1
done
