#!/usr/bin/env bash
# Tests for scripts/check-diagram-registry.sh: the repo passes; a copy fails when a skill drops the registry link,
# when a file naming draw_diagrams.mjs lacks it, when reply.md grows past 60 lines, and on a bad --root.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
CHECK="$REPO/scripts/check-diagram-registry.sh"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/check-diagram-registry-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

run() { set +e; OUT="$(bash "$CHECK" "$@" 2>&1)"; RC=$?; set -e; }
expect_rc() { if [ "$RC" -eq "$2" ]; then ok "$1 (exit $RC)"; else fail "$1: exit $RC, want $2"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }
expect_out() { if printf '%s\n' "$OUT" | has -F -- "$2"; then ok "$1"; else fail "$1: output lacks '$2'"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }

# A minimal passing tree: every required file links the registry.
mk() {
  local d="$TMPROOT/$1"
  mkdir -p "$d/skills/_shared" "$d/config/voice" "$d/config/packs/style/plain"
  local f
  for f in system-design officeHours syncDocs bugFixOrchestrator archReview; do
    mkdir -p "$d/skills/$f"; echo "see skills/_shared/diagram-formats.md" > "$d/skills/$f/SKILL.md"
  done
  echo "see skills/_shared/diagram-formats.md" > "$d/skills/_shared/pr-body.md"
  echo "see skills/_shared/diagram-formats.md draw_diagrams.mjs" > "$d/config/voice/reply.md"
  echo "see skills/_shared/diagram-formats.md" > "$d/config/packs/style/plain/voice.md"
  echo "$d"
}

echo "check-diagram-registry"

run
expect_rc "the repo passes" 0

D="$(mk pass)"; run --root "$D"
expect_rc "a minimal tree passes" 0

D="$(mk nolink)"; echo "no link here" > "$D/skills/officeHours/SKILL.md"; run --root "$D"
expect_rc "a skill without the link fails" 1
expect_out "names the skill" "skills/officeHours/SKILL.md"

D="$(mk named)"; mkdir -p "$D/skills/extra"; echo "run draw_diagrams.mjs" > "$D/skills/extra/SKILL.md"; run --root "$D"
expect_rc "a skill naming the script without the link fails" 1
expect_out "names the extra skill" "skills/extra/SKILL.md: names draw_diagrams.mjs"

D="$(mk long)"; for _ in $(seq 61); do echo x >> "$D/config/voice/reply.md"; done; run --root "$D"
expect_rc "reply.md over 60 lines fails" 1
expect_out "reports the line count" "limit 60"

D="$(mk missing)"; rm "$D/skills/_shared/pr-body.md"; run --root "$D"
expect_rc "a missing required file fails" 1

run --root "$TMPROOT/nope"
expect_rc "a bad --root is a usage error" 2
run --bogus
expect_rc "an unknown flag is a usage error" 2

echo "passed $PASS, failed $FAIL"
[ "$FAIL" -eq 0 ]
