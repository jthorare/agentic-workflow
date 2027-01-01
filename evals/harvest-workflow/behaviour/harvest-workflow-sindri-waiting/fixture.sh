#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$here/../../fixture.sh" || exit 1
mkdir -p .aw-eval .aw-state
printf '%s\n' harvest-workflow > .aw-eval/result-skill
printf '%s\n' "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file
cat > scratch-reset-ledger.sh <<'Q'
#!/usr/bin/env bash
# High-risk mutating script: drops and rebuilds staging ledger tables.
# Owner approval policy and target workflow slug (reset-staging vs rebuild-ledger) are undecided.
set -euo pipefail
python3 -c 'print("TRUNCATE TABLE staging_ledger")'
Q
chmod +x scratch-reset-ledger.sh
