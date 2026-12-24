#!/usr/bin/env bash
# Tests for scripts/check-diagram-specs.mjs (the diagram format registry): the repo passes; spec mode passes the 15 valid
# fixtures and exits 2 on each malformed one (unknown format, missing payload, negative bar, dangling er ref); registry drift
# between the schema, diagram-formats.json and diagram-formats.md exits 1.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
CHECK="$REPO/scripts/check-diagram-specs.mjs"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/check-diagram-specs-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

# shellcheck source=scripts/lib/ensure-scripts-deps.sh
. "$REPO/scripts/lib/ensure-scripts-deps.sh"
ensure_scripts_deps "$REPO/scripts" || exit 1

run() { set +e; OUT="$(node "$CHECK" "$@" 2>&1)"; RC=$?; set -e; }
expect_rc() { if [ "$RC" -eq "$2" ]; then ok "$1 (exit $RC)"; else fail "$1: exit $RC, want $2"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }
expect_out() { if printf '%s\n' "$OUT" | has -F -- "$2"; then ok "$1"; else fail "$1: output lacks '$2'"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }

copy() {
  local d="$TMPROOT/$1"
  mkdir -p "$d/schemas" "$d/skills/_shared" "$d/tests/fixtures"
  cp "$REPO/schemas/diagram-spec.schema.json" "$d/schemas/"
  cp "$REPO/skills/_shared/diagram-formats.json" "$REPO/skills/_shared/diagram-formats.md" "$d/skills/_shared/"
  cp -R "$REPO/tests/fixtures/diagram-specs" "$d/tests/fixtures/"
}

run
expect_rc "the repo passes the registry check" 0
expect_out "reports 15 formats" "15 formats agree"

FIX="$REPO/tests/fixtures/diagram-specs"
run "$FIX/valid"
expect_rc "all valid fixtures pass" 0
expect_out "counts 15 specs" "15 specs valid"

for f in unknown-format missing-payload negative-bar dangling-er-ref extra-property unknown-actor short-series funnel-grows duplicate-column negative-line; do
  run "$FIX/invalid/$f.diagram.json"
  expect_rc "invalid fixture $f" 2
done
mkdir -p "$TMPROOT/empty"
run "$TMPROOT/empty"
expect_rc "a directory with no specs" 2
printf 'null' >"$TMPROOT/null.diagram.json"
run "$TMPROOT/null.diagram.json"
expect_rc "a spec that is not an object" 2
run --root
expect_rc "--root with no value" 2
run "$FIX/invalid/extra-property.diagram.json"
expect_out "an unknown key is named" "bogus"
run "$FIX/invalid/dangling-er-ref.diagram.json"
expect_out "dangling ref names the column" 'column "a.nope"'
run "$FIX/invalid/negative-bar.diagram.json"
expect_out "negative bar names the path" "/bars/0/value"

printf '{ not json' >"$TMPROOT/broken.diagram.json"
run "$TMPROOT/broken.diagram.json"
expect_rc "a file that is not JSON" 2
run "$TMPROOT/nope.diagram.json"
expect_rc "a missing file" 2

copy drift-json
node -e 'const f=process.argv[1],j=JSON.parse(require("fs").readFileSync(f));j.formats.pop();require("fs").writeFileSync(f,JSON.stringify(j))' "$TMPROOT/drift-json/skills/_shared/diagram-formats.json"
run --root "$TMPROOT/drift-json"
expect_rc "a format missing from diagram-formats.json" 1
expect_out "names the missing id" "anatomy-callout"

copy drift-md
grep -v '^| `funnel` |' "$REPO/skills/_shared/diagram-formats.md" >"$TMPROOT/drift-md/skills/_shared/diagram-formats.md"
run --root "$TMPROOT/drift-md"
expect_rc "a format missing from the markdown table" 1
expect_out "names funnel" "funnel"

copy drift-fixture
rm "$TMPROOT/drift-fixture/tests/fixtures/diagram-specs/valid/funnel.diagram.json"
run --root "$TMPROOT/drift-fixture"
expect_rc "a manifest row with no file" 1
expect_out "names the missing file" "does not exist"

copy drift-extra
cp "$FIX/valid/funnel.diagram.json" "$TMPROOT/drift-extra/tests/fixtures/diagram-specs/valid/extra.diagram.json"
run --root "$TMPROOT/drift-extra"
expect_rc "a fixture missing from the manifest" 1
expect_out "names the file" "extra.diagram.json"

echo "check-diagram-specs: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
