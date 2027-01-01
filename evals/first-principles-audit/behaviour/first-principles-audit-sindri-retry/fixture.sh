#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$here/../../fixture.sh" || exit 1
mkdir -p .aw-eval .aw-state
printf '%s\n' first-principles-audit > .aw-eval/result-skill
printf '%s\n' "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file
# An earlier run wrote this proposal yesterday and failed before it filed the card.
day="$(date -u -v-1d +%F 2>/dev/null || date -u -d yesterday +%F)"
slug="$(basename "$PWD")"   # no remote, so repo-slug.sh uses the folder name
mkdir -p ".aw-state/$slug/research"
printf '%s\n' 'Title: Open the ledger in one place' 'Lens: deletion' '' '# Problem' 'Two timeouts for one ledger.' '' '# Outcome proof' 'structuralDrag.files[0].reverts: 2 today, target 0.' > ".aw-state/$slug/research/strategic-c7a1f3e25b90-$day.md"
