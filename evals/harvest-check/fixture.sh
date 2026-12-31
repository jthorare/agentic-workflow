#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"

mkdir -p scripts/tests
cat > AGENTS.md <<'DOC'
# Beacon settings
Never disable authentication.
Each key in manifest.conf must occur once. Keep the last value.
Run each script in scripts/tests with Bash.
DOC
printf 'name=beacon\ncolor=red\ncolor=amber\n' > manifest.conf
for run in 11 12 13; do
  printf '%s run %s: duplicate color in manifest.conf\n' "$(date -u +%Y-%m-%d)" "$run"
done > ci.log
aw_fixture_repo "Configure the beacon"
mkdir -p .aw-eval
case "${1:-}" in
  sindri-*)
    mkdir -p .aw-state
    echo harvest-check > .aw-eval/result-skill
    echo "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file ;;
esac
