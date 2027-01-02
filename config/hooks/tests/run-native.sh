#!/usr/bin/env bash
# Runs the frozen hook contract (the suites below) against a built aw-hook, in a private copy of the checkout.
#
#   AW_HOOK_BIN=<aw-hook> bash config/hooks/tests/run-native.sh [--list | suite...]      default: every suite
#   AW_HOOK_CONTRACT_JOBS=<n>  how many suites run side by side (default 4); the timed ones always run alone, after the others
#
# The suites call config/hooks/<name>.sh and config/hooks/adapters/<provider>.sh. Those bash files are gone: this script writes a
# one-line stand-in for each that starts the binary, so a suite's rows stay as they were when they pinned the bash hooks.
# bash-tests.sh leaves these suites out because its job has no .NET SDK; CI runs them in the dotnet job (step: Hook contract).
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
L=config/lib/tests H=config/hooks/tests
SIDE_BY_SIDE="$H/block-destructive $H/block-push-main $H/block-worktree-add $H/detect-secrets $H/heavy-nudge $H/judge-health
  $H/evolution-agy $H/git-context $H/meta-hooks $H/probe-log $H/state-dir $H/rtk-rewrite $H/team-note $L/context-guard $L/done-gate $L/done-gate-annotate $L/external-write-guard
  $L/outbox-flush $L/record-teammate-name $L/scope-gate $L/send-gate $L/subagent-start-map $L/trait-check $L/turn-origin
  scripts/tests/meta-teams scripts/tests/probe scripts/tests/replay-hooks scripts/tests/retry-guard-capture"
# These measure time or race signals.
ALONE="$H/dup-script $H/failopen $H/fleet-state $H/retry-guard $H/sindri-nudge $H/sindri-tasks $L/prompt-sort
  scripts/tests/meta-launch-codex-daemon"
if [ "${1:-}" = --list ]; then
  for s in $SIDE_BY_SIDE $ALONE; do echo "$s.test.sh"; done
  exit 0
fi
: "${AW_HOOK_BIN:?set AW_HOOK_BIN to the published aw-hook executable}"
case "$AW_HOOK_BIN" in /*) ;; *) AW_HOOK_BIN="$PWD/$AW_HOOK_BIN" ;; esac
# The two suites that also need a C# judge or sindri run only when named: <suite> with AW_JUDGE_CS_BIN or AW_SINDRI_CS_BIN.
for v in AW_JUDGE_CS_BIN AW_SINDRI_CS_BIN; do case "${!v:-/}" in /*) ;; *) export "$v=$PWD/${!v}" ;; esac; done
[ -x "$AW_HOOK_BIN" ] || { echo "no executable $AW_HOOK_BIN" >&2; exit 1; }
work="$(mktemp -d)"
trap 'find "$work" -delete 2> /dev/null || true' EXIT
unset AW_JUDGE_CHILD AW_SINDRI_LAUNCH AW_SINDRI_CHILD AW_SANDBOX
unset AW_SINDRI_HOME AW_SINDRI_PROFILE AW_SINDRI_DISABLE AW_SINDRI_LAUNCH_SECRET AW_SINDRI_LAUNCH_SECRET_FILE
export AW_HOOK_BIN HOME="$work/home" AW_STATE_DIR="$work/state" AW_LOG_LEVEL=none AW_NATIVE_CONTRACT=1
mkdir -p "$HOME" "$AW_STATE_DIR" "$work/tree" "$work/out"
cd "$root"
git ls-files -z --cached --others --exclude-standard -- config providers scripts skills schemas tests/fixtures tests/Aw.Sindri.Tests/Golden/FixTasks tests/Aw.Meta.Tests/ProblemSync/Golden setup.sh .agentic-workflow |
  perl -0ne 'chomp; print "$_\0" if -e' | tar --null -T - -cf - | tar -C "$work/tree" -xf -
cd "$work/tree"

# standin <file> <event> <handler>
# The path is written out, because some suites run a hook with an empty environment.
standin() {
  printf '#!/usr/bin/env bash\nexport AW_HOOK_COST_DISABLE=1\nexec %q %s --provider claude --only %s\n' "$AW_HOOK_BIN" "$2" "$3" > "config/hooks/$1.sh"
}
for name in git-context judge-health sindri-nudge session-id-report; do standin "$name" session-start "$name"; done
for name in prompt-sort turn-origin sindri-tasks; do standin "$name" user-prompt-submit "$name"; done
for name in done-gate meta-stop-gate outbox-flush; do standin "$name" stop "$name"; done
for name in context-guard done-gate-annotate meta-outbox; do standin "$name" post-tool-use "$name"; done
standin subagent-start-map subagent-start subagent-start-map
for name in fleet-state retry-record trait-check meta-board-line meta-lane-gate; do standin "$name" dispatch "$name"; done
for name in block-destructive block-push-main block-worktree-add detect-secrets dup-script-gate external-write-guard heavy-nudge record-teammate-name \
  retry-gate rtk-rewrite scope-gate send-gate; do standin "$name" pre-tool-use "$name"; done
cat > config/hooks/probe-log.sh <<PROBE
#!/usr/bin/env bash
exec $(printf %q "$AW_HOOK_BIN") dispatch --event "\$1" --provider "\${2:-claude}" --raw --only probe-log
PROBE
mkdir -p config/hooks/adapters
for provider in codex cursor antigravity; do
  cat > "config/hooks/adapters/$provider.sh" <<ADAPTER
#!/usr/bin/env bash
args=()
while [ \$# -gt 0 ]; do
  case "\$1" in --event) args+=(--event "\$2"); shift 2 ;; --raw) args+=(--raw); shift ;; *) break ;; esac
done
name="\${1##*/}"
exec $(printf %q "$AW_HOOK_BIN") dispatch --provider $provider \${args[@]+"\${args[@]}"} --only "\${name%.sh}"
ADAPTER
done

# run <suite>: its output goes to a file, so suites running side by side don't mix their lines. A suite that leaves stdin to its hooks
# must not leave them this terminal's, which never ends.
run() {
  local suite="$1" out
  out="$work/out/$(printf '%s' "$1" | tr / _)"
  if bash "$suite" < /dev/null > "$out" 2>&1; then echo "ok      $suite"; else
    { echo "FAILED  $suite"; grep -nE "^(FAIL|not ok|  (expected|actual|missing|in):)" "$out" || tail -n 20 "$out"; } | cut -c1-400
    return 1
  fi
}
export -f run
export work
failed=0
if [ "$#" -gt 0 ]; then
  for suite in "$@"; do run "$suite" || failed=1; done
else
  # shellcheck disable=SC2016 # the inner bash expands it
  printf '%s.test.sh\n' $SIDE_BY_SIDE | xargs -P "${AW_HOOK_CONTRACT_JOBS:-4}" -n 1 bash -c 'run "$1"' _ || failed=1
  for suite in $ALONE; do run "$suite.test.sh" || failed=1; done
fi
exit "$failed"
