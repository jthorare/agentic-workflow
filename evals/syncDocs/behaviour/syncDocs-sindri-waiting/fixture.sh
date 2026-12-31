#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
bash "$here/../../fixture.sh"
export AW_GIT_MODE=full
git checkout -q -b docs-42
git branch -D main
mkdir -p .aw-eval .aw-state
printf '%s\n' syncDocs > .aw-eval/result-skill
printf '%s\n' "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file
