#!/usr/bin/env bash
# Tests for scripts/ci/plan-jobs.mjs — ci.yml's optional jobs and the split of the C# tests over runners. A wrong answer here either
# leaves a test project out of every shard, or skips a job whose skip "CI result" then takes for fine.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/.github/workflows/ci.yml"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }
is()   { [ "$2" = "$3" ] && ok "$1" || fail "$1: '$2', want '$3'"; }
# plan [<key=value>...]: the answer for a change that reaches nothing, but for the given outputs
plan() {
  { printf '%s\n' dotnet_full=false projects= aot_packages= judge_hooks=false sandbox=false tool_suites=false scaffold=false; [ $# = 0 ] || printf '%s\n' "$@"; } \
    | node "$ROOT/scripts/ci/plan-jobs.mjs"
}
jobs() { plan "$@" | sed -n 's/^jobs=//p' | jq -r 'join(" ")'; }
shards() { plan "$@" | sed -n 's/^shards=//p' | jq -r '[.[] | .name + "=" + .projects] | join("; ")'; }

is "a change that reaches nothing starts no optional job" "$(jobs)" ""
is "and has no shard" "$(plan | grep '^shards=')" "shards=[]"
is "a test project runs in a shard" "$(jobs projects=tests/Aw.Meta.Tests)" "dotnet-tests"
is "a sandbox change runs the hook contract and the sandbox" "$(jobs projects=tests/Aw.Sindri.Tests sandbox=true)" "dotnet-tests dotnet-hooks dotnet-sandbox"
is "a hook change that reaches no test project too" "$(jobs judge_hooks=true)" "dotnet-hooks dotnet-sandbox"
is "the suites that build a tool run in dotnet-hooks" "$(jobs tool_suites=true)" "dotnet-hooks"
is "a package with a smoke of its own runs it" "$(jobs "aot_packages=Meta")" "dotnet-aot"
is "the judge's and aw-hook's smokes are in dotnet-hooks" "$(jobs "aot_packages=Hooks Judge" judge_hooks=true)" "dotnet-hooks dotnet-sandbox"
is "the scaffold job runs when it is asked for" "$(jobs scaffold=true)" "scaffold"
is "small projects share a shard, a slow one has its own" \
  "$(shards "projects=tests/Aw.Meta.Tests tests/Aw.New.Tests tests/Aw.Sindri.Tests")" "sindri-1=tests/Aw.Sindri.Tests; sindri-2=tests/Aw.Sindri.Tests; others=tests/Aw.Meta.Tests tests/Aw.New.Tests"

# the whole solution, from the real tree
everything="$(bash "$ROOT/scripts/ci/changed-areas.sh" push | node "$ROOT/scripts/ci/plan-jobs.mjs")"
# The second half of the split project is the first one's filter turned around, so together they are the whole project.
halves="$(sed -n 's/^shards=//p' <<<"$everything" | jq -c '[.[] | select(.filter != "")]')"
is "only the two halves have a filter, and both are one project" "$(jq -r '[length, (map(.projects) | unique | length)] | join(" ")' <<<"$halves")" "2 1"
is "the second half runs what the first leaves out" "$(jq -r '.[1].filter' <<<"$halves")" "$(jq -r '.[0].filter | sub("^--filter-namespace "; "--filter-not-namespace ")' <<<"$halves")"
for pattern in $(jq -r '.[0].filter | split(" ")[1:][]' <<<"$halves" | sed 's/^Aw\.Sindri\.Tests\.//; s/\*$//'); do
  [ -d "$ROOT/tests/Aw.Sindri.Tests/$pattern" ] && ok "$pattern is a folder of Aw.Sindri.Tests" || fail "$pattern is gone: the first half runs fewer tests"
done
is "the whole solution runs every test project once" \
  "$(sed -n 's/^shards=//p' <<<"$everything" | jq -r '[.[] | select(.name != "sindri-2") | .projects | split(" ")[]] | sort[]' | sort)" \
  "$(cd "$ROOT" && git ls-files 'tests/*.Tests/*.csproj' | awk -F/ 'NF == 3 { print $1 "/" $2 }' | sort)"
gone=""
for name in $(sed -n '/^const SHARDS = {/,/^};/p' "$ROOT/scripts/ci/plan-jobs.mjs" | grep -oE '"Aw\.[A-Za-z.]+"' | tr -d '"'); do [ -d "$ROOT/tests/$name" ] || gone="$gone $name"; done
is "every project that a shard names exists" "$gone" ""
in_ci="$(grep -oE "jobs \|\| '\[\]'\), '[a-z-]+'" "$CI" | grep -oE "[a-z-]+'$" | tr -d "'" | sort | tr '\n' ' ')"
is "the whole solution starts every optional job of ci.yml" "$(sed -n 's/^jobs=//p' <<<"$everything" | jq -r '.[]' | sort | tr '\n' ' ')" "$in_ci"

echo "projects=" | node "$ROOT/scripts/ci/plan-jobs.mjs" > /dev/null 2>&1; is "a missing output is an error, never an empty plan" "$?" 1

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
