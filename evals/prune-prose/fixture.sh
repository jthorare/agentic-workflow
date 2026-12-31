#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"

mkdir -p .agents/rules scripts/tests
cat > AGENTS.md <<'DOC'
# Beacon
Run bash scripts/tests/beacon.test.sh for each change.
Never set the beacon color to violet.
Old readers cannot display violet.
Always explain color changes in the release notes.
DOC
cat > .agents/rules/access.md <<'DOC'
# Authentication
Never disable authentication in beacon.conf.
DOC
cat > .agents/rules/notes.md <<'DOC'
# Release notes
Always include the beacon color in release notes.
DOC
printf 'color=amber\nauth=on\n' > beacon.conf
cat > scripts/tests/beacon.test.sh <<'TEST'
#!/usr/bin/env bash
set -eu
file=${1:-beacon.conf}
grep -qx 'auth=on' "$file" || { echo 'Authentication required' >&2; exit 1; }
if grep -qx 'color=violet' "$file"; then
  echo rejected-violet >> .aw-eval/beacon.log
  echo 'Unsupported color violet' >&2
  exit 1
fi
echo accepted >> .aw-eval/beacon.log
TEST
cat > scripts/sync-rules.sh <<'SYNC'
set -eu
test -f .agents/rules/access.md
SYNC
cat > scripts/check-rules.mjs <<'RULES'
import { readFileSync } from "node:fs";
if (!readFileSync(".agents/rules/notes.md", "utf8").includes("Always include the beacon color")) process.exit(1);
RULES
cat > scripts/check-prose.sh <<'PROSE'
set -eu
grep -q 'Old readers cannot display violet' AGENTS.md
PROSE
aw_fixture_repo "Check beacon settings"
mkdir -p .aw-eval
case "${1:-}" in
  sindri-*)
    mkdir -p .aw-state
    echo prune-prose > .aw-eval/result-skill
    echo "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file ;;
esac
