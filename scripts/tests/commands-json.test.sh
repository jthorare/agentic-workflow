#!/usr/bin/env bash
# Tests for this repo's own .agentic-workflow/commands.json, read as a fresh checkout reads it (bash scripts/aw-commands.sh, before
# ./setup.sh). AGENTS.md sends every session here for its commands, so the daily searches must find them. The reader itself is
# covered by aw-commands.test.sh, which also validates both catalogs against the JSON Schema.
# Run: bash scripts/tests/commands-json.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CAT="$ROOT/.agentic-workflow/commands.json"
export AW_COMMANDS_TOOLKIT="$ROOT/config/commands.toolkit.json"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
cmd() { (cd "$ROOT" && bash scripts/aw-commands.sh "$@"); }
finds() { # finds <id> <words...>: the search lists the entry
  local id="$1" out; shift
  out="$(cmd search "$@" | cut -d' ' -f1 | grep -x "$id")"
  check "search $*: finds $id" "$out" "$id"
}

echo "# schema_search_and_truncation_counter"
cmd validate > /dev/null 2>&1; check "the catalogs validate" "$?" "0"
n="$(jq '.entries | length' "$CAT")"
check "28 to 35 entries (has $n)" "$([ "$n" -ge 28 ] && [ "$n" -le 35 ] && echo yes || echo no)" "yes"
check "no id is in the toolkit catalog too" "$(jq -rs '[.[].entries[].id] | group_by(.) | map(select(length > 1) | .[0]) | join(",")' "$CAT" "$AW_COMMANDS_TOOLKIT")" ""

finds dotnet-build dotnet build
finds dotnet-test-unit unit tests
finds dotnet-test-integration integration tests
finds dotnet-format format
finds bash-tests bash tests
finds aw-readiness-check readiness
finds aw-packets-validate packet
finds bugfix-status bugfix
finds ui-evidence-doctor ui evidence
finds sindri-context-query sindri context
finds sindri-workflows sindri workflows

out="$(cmd search sindri)"
check "a broad search prints 10 entries" "$(grep -c '\]$' <<< "$out")" "10"
check "...and counts the rest" "$(tail -1 <<< "$out" | grep -cE '^showing 10 of [0-9]+ matches$')" "1"

# A script that runs dotnet itself has no dotnet in its argv: read each script an entry names. install-cs.sh and setup.sh take the
# lock themselves (AGENTS.md).
unlocked=""
while IFS=$'\t' read -r id argv; do
  case "$argv" in "bash scripts/heavy.sh "*) continue ;; esac
  case "$id" in install-cs | setup-dry-run) continue ;; esac
  hit=""
  case " $argv " in *" dotnet "*) hit=1 ;; esac
  for word in $argv; do
    [ -f "$ROOT/$word" ] || continue
    grep -vE '^[[:space:]]*(#|//|\*)' "$ROOT/$word" | grep -E '"dotnet"|\$\{?DOTNET([^_]|$)|(^|[;&|(])[[:space:]]*dotnet (build|test|restore|publish|format|run)' > /dev/null && hit=1
  done
  [ -z "$hit" ] || unlocked="$unlocked$id "
done < <(jq -r '.entries[] | [.id, (.run.argv | join(" "))] | @tsv' "$CAT")
check "each entry that runs dotnet, also through its script, goes through the heavy lock" "$unlocked" ""
exit "$fail"
