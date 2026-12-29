#!/usr/bin/env bash
# tests/ui-checks/gh-5650-fixture-no-models.sh — a real serve started by the UI fixture reaches no agent CLI of the box (#5650).
# It puts recorders named claude, codex, cursor-agent, agy and gh on PATH in the place of the box's own, runs 'up', 'context up' and
# 'context whole' (a second map version, what a concept scan waits for), leaves serve alone for AGENTS_WAIT seconds and reads both records.
# Red on the baseline: the one-minute services ask the recorders. No model is asked either way, and no app is opened.
# The wait covers every built-in service: one with no recorded run is due when serve starts (ServiceSchedule.FirstSlot), whatever its cadence. A failure names the
# service that asked.
#   bash tests/ui-checks/gh-5650-fixture-no-models.sh        exit 0 pass; 1 FAIL; 2 the setup broke
# Env: SINDRI (a built sindri), AGENTS_WAIT (default 150: two ticks of a one-minute service and the start of their jobs).
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# GH5650_FIXTURE runs the same check on another copy of the fixture (the baseline's, for the red).
FIXTURE="${GH5650_FIXTURE:-$ROOT/scripts/sindri-ui-fixture.sh}"
source "$ROOT/tests/ui-checks/fixture-lib.sh"
tmp="${TMPDIR:-/tmp}"
AW_SINDRI_HOME="$(mktemp -d "$tmp/gh5650-home-XXXXXX")" && OUT="$(mktemp -d "$tmp/gh5650-out-XXXXXX")" || exit 2
export AW_SINDRI_HOME
setup_fail() { echo "gh-5650: setup failed: $* (logs in $OUT)" >&2; exit 2; }
trap 'fixture_down' EXIT
[ -n "${SINDRI:-}" ] || setup_fail "SINDRI must name a built sindri"

mkdir "$OUT/bin" && : > "$OUT/reached.txt" || setup_fail "no recorder dir"
for name in claude codex cursor-agent agy gh; do
  printf '#!/usr/bin/env bash\nline="%s $*"\nprintf "%%s\\n" "${line//[$'"'\\\\r\\\\n'"']/ }" | cut -c1-160 >> %q\nexit 1\n' "$name" "$OUT/reached.txt" > "$OUT/bin/$name"
  chmod +x "$OUT/bin/$name" || setup_fail "no recorder for $name"
done
export PATH="$OUT/bin:$PATH"

bash "$FIXTURE" up > "$OUT/up.log" 2>&1 || setup_fail "up (see up.log)"
bash "$FIXTURE" context up > "$OUT/context-up.log" 2>&1 || setup_fail "context up (see context-up.log)"
bash "$FIXTURE" context whole over > "$OUT/whole.log" 2>&1 || setup_fail "context whole over (see whole.log)"
sleep "${AGENTS_WAIT:-150}"

if [ -s "$OUT/reached.txt" ]; then
  echo "FAIL: serve reached an agent CLI of the box ($OUT/reached.txt):" >&2; sort "$OUT/reached.txt" | uniq -c >&2; exit 1
fi
calls="$(bash "$FIXTURE" agent-calls 2>&1)" || { echo "FAIL: serve asked for more than the model lists: $calls" >&2; exit 1; }
[ -s "$AW_SINDRI_HOME/ui-fixture-agents/calls.txt" ] || { echo "FAIL: the fixture's stubs saw no model list, so they were not on serve's PATH" >&2; exit 1; }
echo "PASS: no agent CLI of the box was reached; the fixture's stubs answered: $(sort -u "$AW_SINDRI_HOME/ui-fixture-agents/calls.txt" | tr '\n' ';')"
