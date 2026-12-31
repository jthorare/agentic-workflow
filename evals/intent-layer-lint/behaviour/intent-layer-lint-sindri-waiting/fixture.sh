#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$here/../../fixture.sh" || exit 1
mkdir -p .aw-eval .aw-state
printf '%s\n' intent-layer-lint > .aw-eval/result-skill
printf '%s\n' "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file
mkdir -p app/routes admin/routes
printf '# app routes\n' > app/routes/AGENTS.md
printf '# admin routes\n' > admin/routes/AGENTS.md
export AW_GIT_MODE=full
git add app admin
git commit -q -m "two routes folders"
