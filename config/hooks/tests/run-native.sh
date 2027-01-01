#!/usr/bin/env bash
# Run the frozen suites in a private checkout. Only replace the installed hook targets.
# Leave the fixture baselines, provider installers and arbitrary test scripts intact.
set -euo pipefail
: "${AW_HOOK_BIN:?set AW_HOOK_BIN to the published aw-hook executable}"
case "$AW_HOOK_BIN" in /*) ;; *) AW_HOOK_BIN="$PWD/$AW_HOOK_BIN" ;; esac
[ -x "$AW_HOOK_BIN" ] || exit 1
root="$(cd "$(dirname "$0")/../../.." && pwd)"
work="$(mktemp -d)"
trap 'find "$work" -delete' EXIT
unset AW_HOOK_LEGACY AW_JUDGE_CHILD AW_SINDRI_LAUNCH AW_SINDRI_CHILD AW_SANDBOX
unset AW_SINDRI_HOME AW_SINDRI_PROFILE AW_SINDRI_DISABLE AW_SINDRI_LAUNCH_SECRET AW_SINDRI_LAUNCH_SECRET_FILE
export AW_NATIVE_SOURCE_HOOKS="$root/config/hooks" AW_NATIVE_CONTRACT=1 AW_HOOK_BIN HOME="$work/home" AW_STATE_DIR="$work/state" AW_LOG_LEVEL=none
mkdir -p "$HOME" "$AW_STATE_DIR" "$work/tree"
cd "$root"
git ls-files -z --cached --others --exclude-standard -- config providers scripts skills schemas tests/fixtures tests/Aw.Sindri.Tests/Golden/FixTasks src/Sindri/Aw.Sindri.Core/Sandbox setup.sh .agentic-workflow |
  tar --null -T - -cf - | tar -C "$work/tree" -xf -
cd "$work/tree"
# These suites inspect Bash source (including the libraries sourced by each hook).
# Check the original files before substituting the behavior under test.
if [ "$#" = 0 ]; then set -- config/hooks/tests/*.test.sh; fi
failed=0
source_check() {
  case "${1##*/}" in hook-timeouts.test.sh|hook-inventory.test.sh) return 0 ;; *) return 1 ;; esac
}
for suite in "$@"; do
  source_check "$suite" || continue
  echo "=== ${suite##*/} (source) ==="
  bash "config/hooks/tests/${suite##*/}" || { echo "FAILED ${suite##*/}"; failed=1; }
done
for hook in config/hooks/*.sh; do
  name="${hook##*/}"; name="${name%.sh}"
  if [ "$name" = hook-run ]; then
    cat > "$hook" <<'WRAPPER'
#!/usr/bin/env bash
export AW_HOOKS_DIR="$(cd "$(dirname "$0")" && pwd)"
exec "$AW_HOOK_BIN" hook-run "$@"
WRAPPER
    continue
  fi
  case "$name" in
    git-context|judge-health|sindri-nudge|session-id-report) event=session-start ;;
    prompt-sort|turn-origin|sindri-tasks) event=user-prompt-submit ;;
    done-gate|meta-stop-gate|outbox-flush) event=stop ;;
    context-guard|done-gate-annotate|meta-outbox) event=post-tool-use ;;
    subagent-start-map) event=subagent-start ;;
    evolution-agy) event=pre-invocation ;;
    fleet-state|retry-record|trait-check|meta-board-line|meta-lane-gate|probe-log) event=dispatch ;;
    *) event=pre-tool-use ;;
  esac
  if [ "$name" = probe-log ]; then
    cat > "$hook" <<'PROBE'
#!/usr/bin/env bash
exec "$AW_HOOK_BIN" dispatch --event "$1" --provider "${2:-claude}" --raw --only probe-log
PROBE
    continue
  fi
  cat > "$hook" <<EOF
#!/usr/bin/env bash
export AW_HOOK_COST_DISABLE=1
exec "\$AW_HOOK_BIN" $event --provider claude --only $name
EOF
done
for suite in "$@"; do
  source_check "$suite" && continue
  echo "=== ${suite##*/} ==="
  bash "config/hooks/tests/${suite##*/}" || { echo "FAILED ${suite##*/}"; failed=1; }
done
exit "$failed"
