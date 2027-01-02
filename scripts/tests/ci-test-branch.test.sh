#!/usr/bin/env bash
# Tests for scripts/ci/test-branch.sh and scripts/ci/affected-tests.sh: which test projects a change chooses, how they are
# split, what is refused and what the result says. A scratch repo and a stub dotnet. Linux only (GNU realpath).
# Run: bash scripts/tests/ci-test-branch.test.sh
set -uo pipefail
command -v flock > /dev/null || { echo "skip - no flock: the test-branch workflow runs on linux only"; exit 0; }
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SCRIPT="$ROOT/scripts/ci/test-branch.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
WORK="$(mktemp -d)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid
unset PROJECTS FILTER BASE_REF GITHUB_STEP_SUMMARY GITHUB_ACTIONS

R="$WORK/repo"
file() { mkdir -p "$(dirname "$R/$1")"; printf '%s\n' "${2:-x}" > "$R/$1"; }
project() { # dir, referenced csproj..., as ProjectReference lines
  local dir=$1 lines="" ref; shift
  for ref in "$@"; do lines+="<ProjectReference Include=\"$ref\" />"$'\n'; done
  file "$dir/${dir##*/}.csproj" "<Project>"$'\n'"$lines</Project>"
}
git init -q -b main "$R"
project src/Core
project src/Ui
project tests/A.Tests '..\..\src\Core\Core.csproj'
project tests/B.Tests
file tests/B.Tests/B.Tests.csproj '<Project>
<Compile Include="../A.Tests/Shared/*.cs" />
<EmbeddedResource Include="../../config/presets/*.json" />
</Project>'
# C.Tests takes its reference from an imported file, as the Frames projects do
file tests/frames.props '<Project><ItemGroup>
<ProjectReference Include="../../src/Ui/Ui.csproj" />
</ItemGroup></Project>'
file tests/C.Tests/C.Tests.csproj '<Project><Import Project="../frames.props" /></Project>'
project tests/A.Testing
file scripts/ci/full-run.json '{"parts":[{"name":"A","project":"tests/A.Tests","seconds":200},{"name":"B","project":"tests/B.Tests","seconds":200},{"name":"C","project":"tests/C.Tests","seconds":200}]}'
git -C "$R" add -A; git -C "$R" commit -qm base

plan() { (cd "$R" && BASE_REF=main bash "$SCRIPT" plan 2>&1); }
chosen() { plan | sed -n 's/^projects=//p'; }
changed() { # file: the projects chosen for a branch that changes only it
  git -C "$R" checkout -q -B branch main; file "$1" new; git -C "$R" add -A; git -C "$R" commit -qm "$1"; chosen
}
check "a source change chooses the projects that reach it" "$(changed src/Core/a.cs)" "tests/A.Tests"
check "a reference in an imported file counts" "$(changed src/Ui/a.cs)" "tests/C.Tests"
check "a linked source file counts for the project that links it" "$(changed tests/A.Tests/Shared/a.cs)" "tests/A.Tests tests/B.Tests"
check "another file of the linked project does not" "$(changed tests/A.Tests/a.cs)" "tests/A.Tests"
check "a linked file outside src and tests counts" "$(changed config/presets/a.json)" "tests/B.Tests"
git -C "$R" checkout -q -B branch main; file src/Core/moved.cs; git -C "$R" add -A; git -C "$R" commit -qm add; before=$(git -C "$R" rev-parse HEAD)
git -C "$R" mv src/Core/moved.cs src/Ui/moved.cs; git -C "$R" commit -qm move
check "a moved file chooses the project it left too" "$(cd "$R" && BASE_REF=$before bash "$SCRIPT" plan | sed -n 's/^projects=//p')" "tests/A.Tests tests/C.Tests"
check "a build setting chooses every project" "$(changed Directory.Build.props)" "tests/A.Tests tests/B.Tests tests/C.Tests"
check "a docs change chooses none" "$(changed docs/a.md)" ""
check "and its matrix is empty" "$(plan | sed -n 's/^matrix=//p;s/^count=//p' | tr '\n' ' ')" "0 [] "

check "named projects are taken with or without the folder" "$(PROJECTS='B.Tests tests/A.Tests/ B.Tests' chosen)" "tests/A.Tests tests/B.Tests"
check "all is every test project" "$(PROJECTS=all chosen)" "tests/A.Tests tests/B.Tests tests/C.Tests"
check "600 test seconds make three runners" "$(PROJECTS=all plan | sed -n 's/^matrix=//p' | jq -c 'map(.projects)')" '["tests/A.Tests","tests/B.Tests","tests/C.Tests"]'
PROJECTS='A.Testing' plan > "$WORK/out"; rc=$?
check "a project that is no test project is refused" "$rc $(cat "$WORK/out")" "2 test-branch: not a test project: A.Testing"
# shellcheck disable=SC2016  # the text is the attack itself
PROJECTS='$(touch pwned)' plan > /dev/null; check "shell text in the projects is refused" "$? $(ls "$R/pwned" 2> /dev/null)" "2 "
PROJECTS=all FILTER='x; true' plan > /dev/null; check "shell text in the filter is refused" "$?" "2"
PROJECTS=all FILTER='*Tests' plan > /dev/null; check "a class pattern is taken" "$?" "0"
PROJECTS=all FILTER='*LedgerTests Aw.Sindri.* *Ledger* A.B+C *' plan > /dev/null; check "so is every form that xUnit takes" "$?" "0"
# run 51747463787: xUnit refused this one after a build of five and a half minutes
PROJECTS=all FILTER='*Tests *Cli*Tests' plan > "$WORK/out"; rc=$?
check "a star in the middle of a class name is refused before any build" "$rc $(cat "$WORK/out")" \
  "2 test-branch: the filter word '*Cli*Tests' is refused: a '*' goes only at the start or the end of a class name, as in *CliTests, Aw.Sindri.* or *Cli*"
PROJECTS=all FILTER='--no-build' plan > /dev/null; check "an option in the place of a class name is refused" "$?" "2"
PROJECTS=all FILTER='x; true' plan > "$WORK/out"
check "refused shell text is not printed again" "$(grep -c true "$WORK/out")" "0"
PROJECTS=all FILTER='**x' GITHUB_ACTIONS=true plan > "$WORK/out"
check "on GitHub the refusal is an error line of the run" "$(grep -c '^::error::test-branch: the filter word' "$WORK/out")" "1"
# run 51751393365: the error line on stdout went into GITHUB_OUTPUT, and the runner called it an invalid format
check "and nothing of a refusal is on stdout, which is the step's output file" \
  "$(cd "$R" && PROJECTS=all FILTER='**x' GITHUB_ACTIONS=true BASE_REF=main bash "$SCRIPT" plan 2> /dev/null | wc -c | tr -d ' ')" "0"

mkdir -p "$WORK/bin"
# $WORK/nobuild names a folder that does not build, $WORK/red one with a failing test, $WORK/empty one that runs none,
# $WORK/refused one whose test runner refuses its arguments. The exit codes are those of Microsoft.Testing.Platform.
cat > "$WORK/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$WORK/calls"
if [ "$1" = build ]; then [ "$2" != "$(cat "$WORK/nobuild" 2> /dev/null)" ]; exit; fi
dir="" out=""
while [ $# -gt 0 ]; do case "$1" in --project) dir=$2 ;; --results-directory) out=$2 ;; esac; shift; done
[ "$dir" != "$(cat "$WORK/refused" 2> /dev/null)" ] || { echo "Zero tests ran"; exit 5; }
p=2 f=0 s=1 tests='[]'
[ "$dir" != "$(cat "$WORK/red" 2> /dev/null)" ] || { f=1; tests='[{"name":"N.Red","status":"failed"}]'; }
[ "$dir" != "$(cat "$WORK/empty" 2> /dev/null)" ] || { p=0 s=0; }
jq -n --argjson p "$p" --argjson f "$f" --argjson s "$s" --argjson t "$tests" \
  '{results: {summary: {passed: $p, failed: $f, skipped: $s, pending: 0}, tests: $t}}' > "$out/r.ctrf"
[ "$f" = 0 ] || exit 2
STUB
# the two wrappers only run the command after --
chmod +x "$WORK/bin/dotnet"
mkdir -p "$WORK/ci"
cp "$SCRIPT" "$ROOT/scripts/ci/affected-tests.sh" "$ROOT/scripts/ci/affected-projects.mjs" "$WORK/ci/"
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nexec "$@"\n' | tee "$WORK/ci/shm-tmp.sh" > "$WORK/ci/tmp-leak-check.sh"
export WORK
all=(tests/A.Tests tests/B.Tests tests/C.Tests)
both() { # label of the run; runs and reports all three, prints "run-rc report-rc"
  rm -rf "${WORK:?}/results" "$WORK/calls"
  (cd "$R" && PATH="$WORK/bin:$PATH" bash "$WORK/ci/test-branch.sh" run "$WORK/results" "${all[@]}" > "$WORK/run.log" 2>&1); local a=$?
  (cd "$R" && bash "$WORK/ci/test-branch.sh" report "$WORK/results" "${all[@]}" > "$WORK/report" 2>&1); echo "$a $?"
}
row() { grep "| $1 |" "$WORK/report"; }
check "all green" "$(both)" "0 0"
check "with its counts" "$(row A.Tests)" "| A.Tests | 2 | 1 | 0 | passed |"
check "every build is warnings as errors" "$(grep -c '^build .* -warnaserror' "$WORK/calls")" "3"
check "heavy tests never run" "$(grep -c '^test .*--filter-not-trait Lane=heavy' "$WORK/calls")" "3"
echo tests/A.Tests > "$WORK/nobuild"; echo tests/B.Tests > "$WORK/red"
check "a red build and a red test fail both steps" "$(both)" "1 1"
check "the project that did not build says so" "$(row A.Tests)" "| A.Tests | 0 | 0 | 0 | build failed |"
check "the red one says so and names the test" "$(row B.Tests) $(grep -c '^B.Tests: N.Red' "$WORK/report")" "| B.Tests | 2 | 1 | 1 | 1 test failed | 1"
check "and the result says in a sentence that a test failed" "$(grep -c '^A test failed\.' "$WORK/report")" "1"
check "and the third still answered" "$(row C.Tests)" "| C.Tests | 2 | 1 | 0 | passed |"
rm "$WORK/red"
check "a build that fails alone is no failed test" "$(both) $(row A.Tests) $(grep -c '^A test failed\.' "$WORK/report")" "1 1 | A.Tests | 0 | 0 | 0 | build failed | 0"
rm "$WORK/nobuild"; echo tests/C.Tests > "$WORK/empty"
check "a project that ran no test is not green" "$(both) $(row C.Tests)" "0 1 | C.Tests | 0 | 0 | 0 | ran no test |"
check "with a filter it may match nothing" "$(FILTER='*X' both)" "0 0"
check "and its row says that nothing matched" "$(row C.Tests)" "| C.Tests | 0 | 0 | 0 | no test matched the filter |"
check "and the filter reaches dotnet" "$(grep -c -- '--filter-class \*X' "$WORK/calls")" "3"
for dir in "${all[@]}"; do echo "$dir"; done > "$WORK/empty.all"
stub_all() { sed -i "s|cat \"\$WORK/empty\"|grep -xF -- \"\$dir\" \"\$WORK/empty.all\"|" "$WORK/bin/dotnet"; }
cp "$WORK/bin/dotnet" "$WORK/dotnet.keep"; stub_all
check "a filter that matches nothing anywhere fails the result" "$(FILTER='LedgerTests' both)" "0 1"
check "and says so, with the way to write a class name" "$(grep -c '^No test matched the filter\. A class name is the full name with its namespace: write \*LedgerTests, not LedgerTests\.' "$WORK/report")" "1"
cp "$WORK/dotnet.keep" "$WORK/bin/dotnet"; rm "$WORK/empty"
echo tests/A.Tests > "$WORK/refused"
check "a filter that the test runner refuses fails both steps" "$(FILTER='*X' both)" "1 1"
check "its row names the wrong filter" "$(row A.Tests)" "| A.Tests | 0 | 0 | 0 | wrong filter: the test runner refused it (exit 5) |"
check "the result says it in a sentence" "$(grep -c '^Wrong filter: the test runner refused its arguments (exit 5)\.' "$WORK/report")" "1"
check "and so does the log of the test step" "$(grep -c '^test-branch: A.Tests: the test runner refused its arguments (exit 5)' "$WORK/run.log")" "1"
check "without a filter the row blames the arguments, not a filter" "$(both; row A.Tests)" "1 1
| A.Tests | 0 | 0 | 0 | the test runner refused its arguments (exit 5) |"
rm "$WORK/refused"; both > /dev/null
rm "$WORK/results/B.Tests/status"
(cd "$R" && bash "$WORK/ci/test-branch.sh" report "$WORK/results" "${all[@]}" > "$WORK/report" 2>&1)
check "a shard that never answered fails the result" "$? $(row B.Tests)" "1 | B.Tests | 2 | 1 | 0 | no result |"
(cd "$R" && bash "$WORK/ci/test-branch.sh" report "$WORK/none" > "$WORK/report" 2>&1)
check "nothing to test is said, not passed as tests" "$? $(cat "$WORK/report")" "0 No test project is touched by this change: nothing was built or tested."

WF="$ROOT/.github/workflows/test-branch.yml"
check "the workflow starts by hand only" "$(sed -n '/^on:/,/^permissions:/p' "$WF" | grep -cE '^  [a-z_]+:')" "1"
check "no input is written into a script" "$(awk '/run: \|/ {f=1; next} f && NF && !/^          / {f=0} f && /\$\{\{/' "$WF" | grep -c .)" "0"
exit $fail
