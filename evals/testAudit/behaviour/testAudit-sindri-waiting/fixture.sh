#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
bash "$here/../../fixture.sh"
mkdir -p tests/{lending,catalog}/returns
touch tests/{lending,catalog}/returns/test_returns.py
mkdir -p .aw-eval .aw-state
printf '%s\n' testAudit > .aw-eval/result-skill
printf '%s\n' "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file
