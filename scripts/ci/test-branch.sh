#!/usr/bin/env bash
# scripts/ci/test-branch.sh — the steps of .github/workflows/test-branch.yml: one branch, only the test projects it needs.
#
#   scripts/ci/test-branch.sh plan                                prints projects=, count= and matrix= (GitHub outputs)
#   scripts/ci/test-branch.sh run <results dir> <tests/dir>...    builds each with -warnaserror, then runs its tests
#   scripts/ci/test-branch.sh report <results dir> <tests/dir>... one line per project; 1 unless every one passed
#
# Run it from the repo root. PROJECTS (plan): names or tests/ folders, space separated; `all`; empty = what the change
# against BASE_REF (default origin/main) can reach (scripts/ci/affected-tests.sh). FILTER: test class names, space
# separated, `*` allowed. Lane=heavy never runs. Exit: 0 ok, 1 a project did not pass, 2 a refused input or usage.
set -uo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=affected-tests.sh
. "$HERE/affected-tests.sh"
# shellcheck disable=SC2034  # affected-tests.sh reads it
TREE=$PWD
# at most this many runners for one run: the account has 20 for everything
MAX_SHARDS=6
# test seconds one runner takes before a second one pays for its own build
SHARD_SECONDS=240

refuse() { echo "test-branch: $*" >&2; exit 2; }

check_filter() {
  local re='^[A-Za-z0-9_.+* -]*$'
  [[ ${FILTER:-} =~ $re ]] || refuse "the filter takes class names, '*' and spaces only"
}

test_projects() { # every real test project, one tests/ folder a line
  local t
  for t in tests/*.Tests; do
    ! compgen -G "$t/*.csproj" > /dev/null || echo "$t"
  done
}

choose() { # the folders to test, one a line
  local all words word base
  all=$(test_projects)
  read -r -d '' -a words <<< "${PROJECTS:-}"
  if [ ${#words[@]} -eq 0 ]; then
    base=$(git merge-base "${BASE_REF:-origin/main}" HEAD) || refuse "no merge base with ${BASE_REF:-origin/main}"
    affected "$base" HEAD
  elif [ "${words[*]}" = all ]; then
    echo "$all"
  else
    for word in "${words[@]}"; do
      word=tests/${word#tests/}
      grep -qxF -- "${word%/}" <<< "$all" || refuse "not a test project: ${word#tests/}"
      echo "${word%/}"
    done | sort -u
  fi
}

# Neighbours by name share most of their build, so the shards are stretches of the sorted list, cut at equal test time
# (the seconds of scripts/ci/full-run.json; 60 for a project that has none).
matrix() { # the chosen folders on stdin
  jq -Rnc --slurpfile run scripts/ci/full-run.json --argjson max "$MAX_SHARDS" --argjson per "$SHARD_SECONDS" '
    [inputs | select(. != "")] as $dirs
    | [$dirs[] as $d | {d: $d, w: (first($run[0].parts[] | select(.project == $d) | .seconds // empty) // 60)}] as $p
    | ($p | map(.w) | add // 0) as $total
    | ([$max, ($total / $per | ceil)] | min) as $n
    | reduce $p[] as $x ({at: 0, shards: []};
        ((.at + $x.w / 2) * $n / $total | floor) as $i
        | .shards[$i] += [$x.d] | .at += $x.w)
    | .shards | map(select(. != null)) | to_entries | map({shard: (.key + 1), projects: (.value | join(" "))})'
}

plan() {
  check_filter
  local dirs
  dirs=$(choose) || exit $?
  echo "projects=$(tr '\n' ' ' <<< "$dirs" | sed 's/ *$//')"
  echo "count=$(grep -c . <<< "$dirs")"
  echo "matrix=$(matrix <<< "$dirs")"
}

run_projects() { # results dir, folders: every build first, so one red build still lets the others answer
  local out=$1 dir name rc failed=0 filter=() classes
  shift
  check_filter
  read -r -d '' -a classes <<< "${FILTER:-}"
  [ ${#classes[@]} -eq 0 ] || filter=(--filter-class "${classes[@]}")
  local built=()
  for dir in "$@"; do
    name=${dir##*/}
    mkdir -p "$out/$name"
    echo "::group::build $name"
    if dotnet build "$dir" --configuration Release -warnaserror; then built+=("$dir")
    else echo "build failed" > "$out/$name/status"; failed=1; fi
    echo "::endgroup::"
  done
  for dir in "${built[@]}"; do
    name=${dir##*/}
    echo "::group::test $name"
    rc=0
    bash "$HERE/shm-tmp.sh" -- bash "$HERE/tmp-leak-check.sh" -- dotnet test --project "$dir" --no-build --configuration Release \
      --results-directory "$out/$name" --report-xunit-ctrf --filter-not-trait Lane=heavy "${filter[@]}" \
      --ignore-exit-code 8 || rc=$?
    echo "tests ended with $rc" > "$out/$name/status"
    [ "$rc" = 0 ] || failed=1
    echo "::endgroup::"
  done
  return "$failed"
}

# A project passed when its tests ended with 0 and, without a filter, at least one ran. With a filter, one project may
# match nothing, the whole run may not.
report() { # results dir, folders
  local out=$1 dir name status counts passed skipped failed ran=0 bad=0 table names=""
  shift
  table="| Project | Passed | Skipped | Failed | Result |"$'\n'"|---|---|---|---|---|"
  for dir in "$@"; do
    name=${dir##*/}
    status=$(cat "$out/$name/status" 2> /dev/null || echo "no result")
    counts=$(cat "$out/$name"/*.ctrf 2> /dev/null | jq -rs '[.[].results] |
      "\(map(.summary.passed) | add // 0) \(map(.summary.skipped + .summary.pending) | add // 0) \(map(.summary.failed) | add // 0)"')
    read -r passed skipped failed <<< "${counts:-0 0 0}"
    ran=$((ran + passed + failed))
    names+=$(cat "$out/$name"/*.ctrf 2> /dev/null | jq -r --arg p "$name" '.results.tests[] | select(.status == "failed") | "\($p): \(.name)"')$'\n'
    if [ "$status" = "tests ended with 0" ] && { [ -n "${FILTER:-}" ] || [ $((passed + failed)) -gt 0 ]; }; then status=passed
    else
      [ "$status" != "tests ended with 0" ] || status="ran no test"
      bad=1
    fi
    table+=$'\n'"| $name | $passed | $skipped | $failed | $status |"
  done
  if [ $# = 0 ]; then table="No test project is touched by this change: nothing was built or tested."
  elif [ "$ran" = 0 ]; then table+=$'\n\n'"No test ran at all."; bad=1; fi
  names=$(grep . <<< "$names")
  [ -z "$names" ] || table+=$'\n\n'"Failed tests:"$'\n\n```\n'"$names"$'\n```'
  echo "$table"
  [ -z "${GITHUB_STEP_SUMMARY:-}" ] || echo "$table" >> "$GITHUB_STEP_SUMMARY"
  return "$bad"
}

case "${1:-}" in
  plan) plan ;;
  run) [ $# -ge 3 ] || refuse "usage: test-branch.sh run <results dir> <tests/dir>..."; shift; run_projects "$@" ;;
  report) [ $# -ge 2 ] || refuse "usage: test-branch.sh report <results dir> [<tests/dir>...]"; shift; report "$@" ;;
  *) refuse "usage: test-branch.sh plan|run|report" ;;
esac
